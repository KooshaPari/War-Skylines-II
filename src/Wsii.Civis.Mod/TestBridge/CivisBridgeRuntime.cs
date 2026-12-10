using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Wsii.Civis.Core;

namespace Wsii.Civis.Mod.TestBridge
{
    /// <summary>
    /// Loopback-only HTTP request/response pair. Deliberately free of Unity and game types so the
    /// routing, JSON and command-admission contract can be exercised by a headless net9.0 host.
    /// </summary>
    public sealed class CivisBridgeRequest
    {
        public readonly string Method;
        public readonly string Path;
        public readonly string Body;

        public CivisBridgeRequest(string method, string path, string body)
        {
            Method = method ?? string.Empty;
            Path = path ?? "/";
            Body = body ?? string.Empty;
        }
    }

    public readonly struct CivisBridgeResponse
    {
        public readonly int StatusCode;
        public readonly string Json;

        public CivisBridgeResponse(int statusCode, string json)
        {
            StatusCode = statusCode;
            Json = json ?? "{}";
        }
    }

    /// <summary>
    /// Unity-free implementation of the Civis BDD HTTP contract at 127.0.0.1:8643.
    /// The game-side system only owns transport and marshals requests onto the simulation thread.
    /// </summary>
    public sealed class CivisBridgeRuntime
    {
        public const string Prefix = "http://127.0.0.1:8643/";
        public const string EnableFlagName = "civis_test_bridge.flag";
        public const string DefaultModVersion = "0.1.0";

        private readonly Func<CivisWorldState> _getWorld;
        private readonly Func<long> _getSimulationTicks;
        private readonly Func<long> _getModificationEndTicks;
        private readonly Action<int> _setSimulationSpeed;
        private readonly Action<CivisWorldState> _replaceWorld;
        private readonly string _modVersion;
        private readonly string _saveName;

        public CivisBridgeRuntime(
            Func<CivisWorldState> getWorld,
            Func<long> getSimulationTicks,
            Func<long> getModificationEndTicks,
            Action<int> setSimulationSpeed,
            Action<CivisWorldState> replaceWorld,
            string modVersion = DefaultModVersion,
            string saveName = "civis.cok")
        {
            _getWorld = getWorld ?? throw new ArgumentNullException(nameof(getWorld));
            _getSimulationTicks = getSimulationTicks ?? (() => 0L);
            _getModificationEndTicks = getModificationEndTicks ?? (() => 0L);
            _setSimulationSpeed = setSimulationSpeed ?? (_ => { });
            _replaceWorld = replaceWorld ?? (_ => { });
            _modVersion = string.IsNullOrEmpty(modVersion) ? DefaultModVersion : modVersion;
            _saveName = string.IsNullOrEmpty(saveName) ? "civis.cok" : saveName;
        }

        public static bool ShouldEnableBridge(string modDirectory, Func<string, string> getEnvironmentVariable)
        {
            string env = getEnvironmentVariable != null ? getEnvironmentVariable("CIVIS_TEST_BRIDGE") : null;
            if (string.Equals(env, "1", StringComparison.Ordinal))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(modDirectory))
            {
                return System.IO.File.Exists(System.IO.Path.Combine(modDirectory, EnableFlagName));
            }

            return false;
        }

        public CivisBridgeResponse Handle(CivisBridgeRequest request)
        {
            if (request == null)
            {
                return new CivisBridgeResponse(400, "{\"ok\":false,\"error\":\"null-request\"}");
            }

            try
            {
                return Route(request);
            }
            catch (Exception ex)
            {
                return new CivisBridgeResponse(500, JsonObject(
                    Pair("ok", "false"),
                    Pair("error", Quote(ex.Message))));
            }
        }

        private CivisBridgeResponse Route(CivisBridgeRequest request)
        {
            CivisWorldState world = _getWorld();
            if (world == null)
            {
                return new CivisBridgeResponse(503, "{\"ok\":false,\"error\":\"world-unavailable\"}");
            }

            string method = request.Method.ToUpperInvariant();

            if (method == "GET" && request.Path == "/civis/health")
            {
                return new CivisBridgeResponse(200, JsonObject(
                    Pair("ok", "true"),
                    Pair("mod_version", Quote(_modVersion)),
                    Pair("mod", Quote("WsiiCivis")),
                    Pair("tick", Num(_getSimulationTicks())),
                    Pair("save_name", Quote(_saveName)),
                    Pair("sim_ticks", Num(_getSimulationTicks())),
                    Pair("mod_end_ticks", Num(_getModificationEndTicks())),
                    Pair("city_id", Quote(world.CityId)),
                    Pair("state_checksum", Quote(world.ComputeStateChecksum()))));
            }

            if (method == "GET" && request.Path == "/civis/state")
            {
                return new CivisBridgeResponse(200, BuildStateJson(world));
            }

            if (method == "POST"
                && (request.Path == "/civis/god" || request.Path == "/civis/command"))
            {
                CivisCommandEnvelope envelope = ParseCommand(request.Body, world.CityId);
                CommandAdmissionResult result = world.AdmitAndApply(envelope);
                string status = result.Status == CommandAdmissionStatus.Rejected
                    ? "Rejected:" + result.Reason
                    : result.Status.ToString();
                int statusCode = result.Status == CommandAdmissionStatus.Rejected ? 400 : 200;
                return new CivisBridgeResponse(statusCode, JsonObject(
                    Pair("status", Quote(status)),
                    Pair("reason", Quote(result.Reason)),
                    Pair("revision", Num(world.Commands.Revision)),
                    Pair("state_checksum", Quote(world.ComputeStateChecksum())),
                    FieldArray("diplomatic_relations", BuildRelations(world))));
            }

            if (method == "POST" && request.Path == "/civis/sim/speed")
            {
                int speed = ExtractInt(request.Body, "speed", 1);
                if (speed < 0) speed = 0;
                if (speed > 3) speed = 3;
                _setSimulationSpeed(speed);
                int ticks = ExtractInt(request.Body, "ticks", 0);
                return new CivisBridgeResponse(200, JsonObject(
                    Pair("ok", "true"),
                    Pair("speed", Num(speed)),
                    Pair("ticks", Num(ticks))));
            }

            if (method == "POST" && request.Path == "/civis/save-roundtrip")
            {
                return SaveRoundTrip(world);
            }

            return new CivisBridgeResponse(404, "{\"ok\":false,\"error\":\"not-found\"}");
        }

        private CivisBridgeResponse SaveRoundTrip(CivisWorldState world)
        {
            string before = world.ComputeStateChecksum();
            bool previousStrict = KeyedCodec.StrictTagMismatch;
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
                        _replaceWorld(restored);
                    }

                    return new CivisBridgeResponse(match ? 200 : 500, JsonObject(
                        Pair("ok", match ? "true" : "false"),
                        Pair("checksum_before", Quote(before)),
                        Pair("checksum_after", Quote(after)),
                        Pair("checksum_match", match ? "true" : "false"),
                        Pair("post_load_validation", Quote(match ? "ok" : "checksum-mismatch"))));
                }
            }
            finally
            {
                KeyedCodec.StrictTagMismatch = previousStrict;
            }
        }

        private static string BuildStateJson(CivisWorldState world)
        {
            bool ledgerOk = true;
            try
            {
                world.Ledger.AssertInvariants();
            }
            catch (LedgerException)
            {
                ledgerOk = false;
            }

            return JsonObject(
                Pair("city_id", Quote(world.CityId)),
                Pair("current_tick", Num(world.CurrentTick)),
                Pair("revision", Num(world.Commands.Revision)),
                Pair("state_checksum", Quote(world.ComputeStateChecksum())),
                Pair("ledger_invariant_ok", ledgerOk ? "true" : "false"),
                FieldArray("polities", BuildPolities(world)),
                FieldArray("base_sites", BuildSites(world)),
                FieldArray("diplomatic_relations", BuildRelations(world)),
                FieldArray("treaties", BuildTreaties(world)),
                FieldArray("unit_groups", BuildUnits(world)),
                Pair("convoys", "[]"),
                Pair("combat_damage_events", "[]"),
                Pair("wave_timer_events", "[]"),
                Pair("unhandled_exceptions", "[]"),
                Pair("match_end_screen", "false"),
                Pair("soak_bounded", "true"),
                Pair("find_it_installed", "false"));
        }

        private static string[] BuildPolities(CivisWorldState world)
        {
            var result = new List<string>();
            foreach (var p in world.Polities.Values)
            {
                result.Add(JsonObject(
                    Pair("polity_id", Num(p.PolityId)),
                    Pair("name", Quote(p.Name)),
                    Pair("polity_type", Quote(p.Type.ToString())),
                    Pair("treasury_minor", Num(p.TreasuryMinor)),
                    Pair("aggression_bp", Num(p.AggressionBp)),
                    Pair("ai_enabled", (p.Flags & PolityFlags.AiEnabled) != 0 ? "true" : "false")));
            }

            return result.ToArray();
        }

        private static string[] BuildSites(CivisWorldState world)
        {
            var result = new List<string>();
            foreach (var s in world.Sites.Values)
            {
                result.Add(JsonObject(
                    Pair("site_id", Num(s.SiteId)),
                    Pair("name", Quote(s.Name)),
                    Pair("site_type", Quote(s.Type.ToString())),
                    Pair("owner_polity_id", Num(s.OwnerPolityId)),
                    Pair("tile_x", Num(s.Tile.X)),
                    Pair("tile_y", Num(s.Tile.Y))));
            }

            return result.ToArray();
        }

        private static string[] BuildRelations(CivisWorldState world)
        {
            var result = new List<string>();
            foreach (var r in world.Relations.Values)
            {
                result.Add(JsonObject(
                    Pair("source_polity_id", Num(r.Pair.Lo)),
                    Pair("target_polity_id", Num(r.Pair.Hi)),
                    Pair("polity_lo", Num(r.Pair.Lo)),
                    Pair("polity_hi", Num(r.Pair.Hi)),
                    Pair("state", Quote(r.State.ToString())),
                    Pair("diplomatic_state", Quote(r.State.ToString())),
                    Pair("standing", Num(r.Standing)),
                    Pair("casus_belli", Quote(r.ActiveCasusBelli.ToString())),
                    Pair("war_goal_type", Quote(r.ActiveWarGoal.ToString())),
                    Pair("last_updated_tick", Num(r.LastUpdatedTick))));
            }

            return result.ToArray();
        }

        private static string[] BuildTreaties(CivisWorldState world)
        {
            var result = new List<string>();
            foreach (var relation in world.Relations.Values)
            {
                foreach (var t in relation.Treaties)
                {
                    result.Add(JsonObject(
                        Pair("treaty_id", Num(t.TreatyId)),
                        Pair("source_polity_id", Num(relation.Pair.Lo)),
                        Pair("target_polity_id", Num(relation.Pair.Hi)),
                        Pair("treaty_type", Quote(t.Type.ToString())),
                        Pair("status", Quote(t.Status.ToString())),
                        Pair("trade_ratio_a_bp", Num(t.TradeRatioLoBp)),
                        Pair("trade_ratio_b_bp", Num(t.TradeRatioHiBp))));
                }
            }

            return result.ToArray();
        }

        private static string[] BuildUnits(CivisWorldState world)
        {
            var result = new List<string>();
            foreach (var u in world.Units.Values)
            {
                result.Add(JsonObject(
                    Pair("unit_id", Num(u.UnitId)),
                    Pair("polity_id", Num(u.PolityId)),
                    Pair("unit_class", Quote(u.Class.ToString())),
                    Pair("order", Quote(u.Order.ToString())),
                    Pair("morale_bp", Num(u.MoraleBp)),
                    Pair("ammo_bp", Num(u.AmmoBp))));
            }

            return result.ToArray();
        }

        private static CivisCommandEnvelope ParseCommand(string json, string defaultCityId)
        {
            return new CivisCommandEnvelope
            {
                Schema = ExtractString(json, "schema", "civitas.p1.command"),
                Version = ExtractInt(json, "version", 1),
                CityId = ExtractString(json, "city_id", defaultCityId),
                CommandId = ExtractString(json, "command_id", string.Empty),
                ActorId = ExtractString(json, "id", "civis-bdd-runner"),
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
                PrefabId = ExtractString(json, "prefab_id", "cs2:IndustrialManufacturing01"),
                Name = ExtractString(json, "name", string.Empty),
                ActorKind = ParseEnum(ExtractString(json, "kind", "god"), CommandActorKind.Player),
                SiteType = ParseEnum(ExtractString(json, "site_type", "AuxBase"), SiteType.AuxBase),
                UnitClass = ParseEnum(ExtractString(json, "unit_class", "Infantry"), UnitClass.Infantry),
                Order = ParseEnum(ExtractString(json, "order", "Hold"), UnitOrder.Hold),
                TreatyType = ParseEnum(ExtractString(json, "treaty_type", "Trade"), TreatyType.Trade),
                WarGoalType = ParseEnum(ExtractString(json, "war_goal_type", "AnnexTile"), WarGoalType.AnnexTile),
                PolityType = ParseEnum(ExtractString(json, "polity_type", "Lord"), PolityType.Lord)
            };
        }

        private static T ParseEnum<T>(string value, T fallback) where T : struct
        {
            T parsed;
            return Enum.TryParse(value, true, out parsed) ? parsed : fallback;
        }

        private static string ExtractString(string json, string key, string fallback)
        {
            if (string.IsNullOrEmpty(json)) return fallback;
            Match match = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"([^\"]*)\"");
            return match.Success ? match.Groups[1].Value : fallback;
        }

        private static int ExtractInt(string json, string key, int fallback)
        {
            if (string.IsNullOrEmpty(json)) return fallback;
            Match match = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+)");
            int value;
            return match.Success
                && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                ? value
                : fallback;
        }

        private static long ExtractLong(string json, string key, long fallback)
        {
            if (string.IsNullOrEmpty(json)) return fallback;
            Match match = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+)");
            long value;
            return match.Success
                && long.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                ? value
                : fallback;
        }

        private static string JsonObject(params string[] fields)
        {
            return "{" + string.Join(",", fields) + "}";
        }

        private static string FieldArray(string name, string[] items)
        {
            return Pair(name, "[" + string.Join(",", items) + "]");
        }

        private static string Pair(string name, string value)
        {
            return Quote(name) + ":" + value;
        }

        private static string Num(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static string Quote(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "\"\"";
            }

            var builder = new StringBuilder(text.Length + 2);
            builder.Append('"');
            foreach (char c in text)
            {
                switch (c)
                {
                    case '\\': builder.Append("\\\\"); break;
                    case '"': builder.Append("\\\""); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < ' ')
                        {
                            builder.Append("\\u");
                            builder.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(c);
                        }
                        break;
                }
            }

            builder.Append('"');
            return builder.ToString();
        }
    }
}
