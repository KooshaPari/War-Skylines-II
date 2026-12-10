using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using Game;
using Game.Simulation;
using Wsii.Civis.Mod.Systems;

namespace Wsii.Civis.Mod.TestBridge
{
    /// <summary>
    /// Game-side transport for the localhost-only Civis BDD bridge. All routing and JSON lives in
    /// the Unity-free <see cref="CivisBridgeRuntime"/>; requests are marshalled onto the CS2 main
    /// thread via UIUpdate / ModificationEnd so pause states remain safe.
    /// </summary>
    public sealed partial class CivisTestBridgeSystem : GameSystemBase
    {
        public const string Prefix = CivisBridgeRuntime.Prefix;
        public const string EnableFlagName = CivisBridgeRuntime.EnableFlagName;

        private sealed class PendingRequest
        {
            public readonly HttpListenerContext Context;
            public readonly CivisBridgeRequest Request;

            public PendingRequest(HttpListenerContext context, CivisBridgeRequest request)
            {
                Context = context;
                Request = request;
            }
        }

        private readonly ConcurrentQueue<PendingRequest> _queue = new ConcurrentQueue<PendingRequest>();
        private HttpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;
        private CivisBridgeRuntime _runtime;

        private CivisSimulationSystem _simSystem;
        private CivisCommandBarrierSystem _barrierSystem;
        private SimulationSystem _vanillaSimSystem;

        protected override void OnCreate()
        {
            base.OnCreate();
            _simSystem = World.GetOrCreateSystemManaged<CivisSimulationSystem>();
            _barrierSystem = World.GetOrCreateSystemManaged<CivisCommandBarrierSystem>();
            _vanillaSimSystem = World.GetExistingSystemManaged<SimulationSystem>();

            _runtime = new CivisBridgeRuntime(
                () => _simSystem.State,
                () => _simSystem.SimulationTicks,
                () => _barrierSystem.ModificationEndTicks,
                speed =>
                {
                    if (_vanillaSimSystem != null)
                    {
                        _vanillaSimSystem.selectedSpeed = speed;
                    }
                },
                restored => _simSystem.ReplaceState(restored),
                "0.1.0",
                "civis.cok");

            if (!CivisBridgeRuntime.ShouldEnableBridge(
                    Mod.ModDirectory, Environment.GetEnvironmentVariable))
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
            while (_queue.TryDequeue(out var pending))
            {
                CivisBridgeResponse response;
                try
                {
                    response = _runtime.Handle(pending.Request);
                }
                catch (Exception ex)
                {
                    response = new CivisBridgeResponse(
                        500, "{\"ok\":false,\"error\":\"" + Escape(ex.Message) + "\"}");
                }

                WriteJson(pending.Context.Response, response.StatusCode, response.Json);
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
                    var request = new CivisBridgeRequest(ctx.Request.HttpMethod, path, body);
                    _queue.Enqueue(new PendingRequest(ctx, request));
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

        private static void WriteJson(HttpListenerResponse response, int statusCode, string json)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(json ?? "{}");
            response.StatusCode = statusCode;
            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength64 = bytes.Length;
            using (Stream output = response.OutputStream)
            {
                output.Write(bytes, 0, bytes.Length);
            }
        }

        private static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
