using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Game;
using Game.Simulation;
using Wsii.Civis.Core;
using Wsii.Civis.Mod.Systems;

namespace Wsii.Civis.Mod.TestBridge
{
    /// <summary>
    /// Localhost-only HTTP bridge (127.0.0.1:8643) modeled on CS2MCP for live BDD execution.
    /// Activated only when civis_test_bridge.flag exists in ModDirectory or CIVIS_TEST_BRIDGE=1.
    /// Marshals all HTTP requests onto UIUpdate / ModificationEnd so queries and God commands
    /// execute cleanly on the CS2 main thread even while paused.
    /// </summary>
    public sealed partial class CivisTestBridgeSystem : GameSystemBase
    {
        public const string Prefix = "http://127.0.0.1:8643/";
        public const string EnableFlagName = "civis_test_bridge.flag";

        private sealed class PendingRequest
        {
            public readonly HttpListenerContext Context;
            public readonly string Method;
            public readonly string Path;
            public readonly string Body;

            public PendingRequest(HttpListenerContext context, string method, string path, string body)
            {
                Context = context;
                Method = method;
                Path = path;
                Body = body;
            }
        }

        private readonly ConcurrentQueue<PendingRequest> _queue = new ConcurrentQueue<PendingRequest>();
        private HttpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;

        private CivisSimulationSystem _simSystem;
        private CivisCommandBarrierSystem _barrierSystem;
        private SimulationSystem _vanillaSimSystem;

        protected override void OnCreate()
        {
            base.OnCreate();
            _simSystem = World.GetOrCreateSystemManaged<CivisSimulationSystem>();
            _barrierSystem = World.GetOrCreateSystemManaged<CivisCommandBarrierSystem>();
            _vanillaSimSystem = World.GetExistingSystemManaged<SimulationSystem>();

            if (!ShouldEnableBridge())
            {
                return;
            }

            try
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add(Prefix);
                _listener.Start();
                _running = true;
                _acceptThread = new Thread(AcceptLoop)
                {
                    IsBackground = true,
                    Name = "WsiiCivis.TestBridge"
                };
                _acceptThread.Start();
                Mod.Log.Info("CivisTestBridgeSystem listening on " + Prefix);
            }
            catch (Exception ex)
            {
                _running = false;
                Mod.Log.Warn("CivisTestBridgeSystem disabled: " + ex.Message);
            }
        }

        protected override void OnUpdate()
        {
            while (_queue.TryDequeue(out var req))
            {
                try
                {
                    HandleOnMainThread(req);
                }
                catch (Exception ex)
                {
                    // The client may have disconnected before the main thread drained this
                    // request. Never let a dead response turn a handled error into a new
                    // exception on every ECS update tick.
                    try
                    {
                        WriteJson(req.Context.Response, 500, "{\"ok\":false,\"error\":\"" + Escape(ex.Message) + "\"}");
                    }
                    catch (Exception)
                    {
                        // The request is already gone; drop it.
                    }
                }
            }
        }

        protected override void OnDestroy()
        {
            _running = false;
            try
            {
                _listener?.Stop();
                _listener?.Close();
            }
            catch (Exception)
            {
                // Ignore shutdown race during mod unload.
            }

            while (_queue.TryDequeue(out var leftover))
            {
                try
                {
                    WriteJson(leftover.Context.Response, 503, "{\"ok\":false,\"error\":\"mod-unloading\"}");
                }
                catch (Exception)
                {
                    // Ignore closed response stream.
                }
            }

            base.OnDestroy();
        }

        private static bool ShouldEnableBridge()
        {
            string env = Environment.GetEnvironmentVariable("CIVIS_TEST_BRIDGE");
            if (string.Equals(env, "1", StringComparison.Ordinal))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(Mod.ModDirectory))
            {
                string flag = Path.Combine(Mod.ModDirectory, EnableFlagName);
                if (File.Exists(flag))
                {
                    return true;
                }
            }

            return false;
        }

        private void AcceptLoop()
        {
            while (_running && !Mod.IsUnloading && _listener != null && _listener.IsListening)
            {
                try
                {
                    HttpListenerContext ctx = _listener.GetContext();
                    if (Mod.IsUnloading || !_running)
                    {
                        WriteJson(ctx.Response, 503, "{\"ok\":false,\"error\":\"mod-unloading\"}");
                        continue;
                    }

                    string body = string.Empty;
                    if (ctx.Request.HasEntityBody)
                    {
                        using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                        {
                            body = reader.ReadToEnd();
                        }
                    }

                    string path = ctx.Request.Url != null ? ctx.Request.Url.AbsolutePath : "/";
                    _queue.Enqueue(new PendingRequest(ctx, ctx.Request.HttpMethod, path, body));
                }
                catch (HttpListenerException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception)
                {
                    // Continue serving remaining requests until shutdown.
                }
            }
        }

        private void HandleOnMainThread(PendingRequest req)
        {
            CivisWorldState world = _simSystem.State;
            if (string.Equals(req.Method, "GET", StringComparison.OrdinalIgnoreCase)
                && string.Equals(req.Path, "/civis/health", StringComparison.Ordinal))
            {
                string json = string.Concat(
                    "{\"ok\":true,",
                    "\"mod\":\"", Mod.ModName, "\",",
                    "\"version\":\"0.1.0\",",
                    "\"sim_ticks\":", _simSystem.SimulationTicks.ToString(CultureInfo.InvariantCulture), ",",
                    "\"mod_end_ticks\":", _barrierSystem.ModificationEndTicks.ToString(CultureInfo.InvariantCulture), ",",
                    "\"convoy_count\":", world.Convoys.Count.ToString(CultureInfo.InvariantCulture), ",",
                    "\"city_id\":\"", Escape(world.CityId), "\",",
                    "\"state_checksum\":\"", world.ComputeStateChecksum(), "\"}");
                WriteJson(req.Context.Response, 200, json);
                return;
            }

            if (string.Equals(req.Method, "GET", StringComparison.OrdinalIgnoreCase)
                && string.Equals(req.Path, "/civis/state", StringComparison.Ordinal))
            {
                WriteJson(req.Context.Response, 200, world.ToJsonSummary());
                return;
            }

            if (string.Equals(req.Method, "POST", StringComparison.OrdinalIgnoreCase)
                && (string.Equals(req.Path, "/civis/god", StringComparison.Ordinal)
                    || string.Equals(req.Path, "/civis/command", StringComparison.Ordinal)))
            {
                CivisCommandEnvelope env = ParseMinimalCommand(req.Body, world.CityId);
                CommandAdmissionResult result = world.AdmitAndApply(env);
                int statusCode = result.Status == CommandAdmissionStatus.Rejected ? 400 : 200;
                string json = string.Concat(
                    "{\"status\":\"", result.Status.ToString(), "\",",
                    "\"reason\":\"", Escape(result.Reason), "\",",
                    "\"revision\":", world.Commands.Revision.ToString(CultureInfo.InvariantCulture), ",",
                    "\"state_checksum\":\"", world.ComputeStateChecksum(), "\"}");
                WriteJson(req.Context.Response, statusCode, json);
                return;
            }

            if (string.Equals(req.Method, "POST", StringComparison.OrdinalIgnoreCase)
                && string.Equals(req.Path, "/civis/sim/speed", StringComparison.Ordinal))
            {
                int speed = ExtractInt(req.Body, "speed", 1);
                if (speed < 0) speed = 0;
                if (speed > 3) speed = 3;
                if (_vanillaSimSystem != null)
                {
                    _vanillaSimSystem.selectedSpeed = speed;
                }

                WriteJson(req.Context.Response, 200, "{\"ok\":true,\"speed\":" + speed + "}");
                return;
            }

            if (string.Equals(req.Method, "POST", StringComparison.OrdinalIgnoreCase)
                && string.Equals(req.Path, "/civis/save-roundtrip", StringComparison.Ordinal))
            {
                string before = world.ComputeStateChecksum();
                bool prevStrict = KeyedCodec.StrictTagMismatch;
                try
                {
                    KeyedCodec.StrictTagMismatch = true;
                    using (var stream = new MemoryKeyedStream())
                    {
                        world.Save(stream);
                        stream.ResetForRead();
                        CivisWorldState restored = CivisWorldState.Load(stream);
                        string after = restored.ComputeStateChecksum();
                        bool match = string.Equals(before, after, StringComparison.Ordinal);
                        if (match)
                        {
                            _simSystem.ReplaceState(restored);
                        }

                        string json = string.Concat(
                            "{\"ok\":", match ? "true" : "false", ",",
                            "\"checksum_before\":\"", before, "\",",
                            "\"checksum_after\":\"", after, "\",",
                            "\"checksum_match\":", match ? "true" : "false", "}");
                        WriteJson(req.Context.Response, match ? 200 : 500, json);
                    }
                }
                finally
                {
                    KeyedCodec.StrictTagMismatch = prevStrict;
                }

                return;
            }

            WriteJson(req.Context.Response, 404, "{\"ok\":false,\"error\":\"not-found\"}");
        }

        private static CivisCommandEnvelope ParseMinimalCommand(string json, string defaultCityId)
        {
            var env = new CivisCommandEnvelope
            {
                Schema = ExtractString(json, "schema", "civitas.p1.command"),
                Version = ExtractInt(json, "version", 1),
                CityId = ExtractString(json, "city_id", defaultCityId),
                CommandId = ExtractString(json, "command_id", string.Empty),
                ActorId = ExtractString(json, "id", "bridge"),
                ExpectedRevision = ExtractLong(json, "expected_revision", 0),
                RequestedTick = ExtractLong(json, "requested_tick", 0),
                Type = ExtractString(json, "type", string.Empty),
                SourcePolityId = (uint)Math.Max(0, ExtractInt(json, "source_polity_id", 0)),
                TargetPolityId = (uint)Math.Max(0, ExtractInt(json, "target_polity_id", 0)),
                SiteId = (uint)Math.Max(0, ExtractInt(json, "site_id", 0)),
                UnitId = (uint)Math.Max(0, ExtractInt(json, "unit_id", 0)),
                TileX = ExtractInt(json, "tile_x", 0),
                TileY = ExtractInt(json, "tile_y", 0),
                AggressionBp = ExtractInt(json, "aggression_bp", 3000),
                PrefabId = ExtractString(json, "prefab_id", "cs2:CityHall01"),
                Name = ExtractString(json, "name", string.Empty),
                GoodId = ExtractString(json, "good_id", "food"),
                Quantity = Math.Max(1, ExtractInt(json, "quantity", 20)),
                DestSiteId = (uint)Math.Max(0, ExtractInt(json, "dest_site_id", 0)),
                ConvoyId = (uint)Math.Max(0, ExtractInt(json, "convoy_id", 0)),
                IsTradeConvoy = ExtractInt(json, "is_trade_convoy", 0) != 0
            };

            string actorKind = ExtractString(json, "kind", "god");
            if (Enum.TryParse<CommandActorKind>(actorKind, true, out var parsedActor))
            {
                env.ActorKind = parsedActor;
            }

            string siteType = ExtractString(json, "site_type", "AuxBase");
            if (Enum.TryParse<SiteType>(siteType, true, out var parsedSite))
            {
                env.SiteType = parsedSite;
            }

            string unitClass = ExtractString(json, "unit_class", "Infantry");
            if (Enum.TryParse<UnitClass>(unitClass, true, out var parsedUnit))
            {
                env.UnitClass = parsedUnit;
            }

            string order = ExtractString(json, "order", "Hold");
            if (Enum.TryParse<UnitOrder>(order, true, out var parsedOrder))
            {
                env.Order = parsedOrder;
            }

            string treatyType = ExtractString(json, "treaty_type", "Trade");
            if (Enum.TryParse<TreatyType>(treatyType, true, out var parsedTreaty))
            {
                env.TreatyType = parsedTreaty;
            }

            string warGoal = ExtractString(json, "war_goal_type", "AnnexTile");
            if (Enum.TryParse<WarGoalType>(warGoal, true, out var parsedGoal))
            {
                env.WarGoalType = parsedGoal;
            }

            string polityType = ExtractString(json, "polity_type", "Lord");
            if (Enum.TryParse<PolityType>(polityType, true, out var parsedPolity))
            {
                env.PolityType = parsedPolity;
            }

            return env;
        }

        private static string ExtractString(string json, string key, string fallback)
        {
            if (string.IsNullOrEmpty(json)) return fallback;
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : fallback;
        }

        private static int ExtractInt(string json, string key, int fallback)
        {
            if (string.IsNullOrEmpty(json)) return fallback;
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+)");
            return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
                ? v
                : fallback;
        }

        private static long ExtractLong(string json, string key, long fallback)
        {
            if (string.IsNullOrEmpty(json)) return fallback;
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+)");
            return m.Success && long.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long v)
                ? v
                : fallback;
        }

        private static void WriteJson(HttpListenerResponse response, int statusCode, string json)
        {
            if (response == null)
            {
                return;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(json ?? "{}");
            try
            {
                response.StatusCode = statusCode;
                response.ContentType = "application/json; charset=utf-8";
                response.ContentLength64 = bytes.Length;
                using (Stream output = response.OutputStream)
                {
                    output.Write(bytes, 0, bytes.Length);
                }
            }
            catch (Exception)
            {
                // A test client can disconnect while its request waits on the game's main
                // thread queue. Writing to a disposed HttpListenerResponse must never fail
                // the owning ECS system update.
            }
        }

        private static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
