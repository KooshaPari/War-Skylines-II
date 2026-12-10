using System;
using System.IO;
using System.Net;
using System.Text;
using Wsii.Civis.Core;
using Wsii.Civis.Mod.TestBridge;

namespace Wsii.Civis.TestBridge.Tests
{
    /// <summary>
    /// In-process headless HTTP host for the real bridge runtime. Lets the unmodified Python BDD
    /// runner exercise the C# routing/JSON path on a machine without the game's Unity DLLs.
    /// </summary>
    public static class HeadlessHost
    {
        public static int Serve()
        {
            var world = new CivisWorldState();
            var runtime = new CivisBridgeRuntime(
                () => world,
                () => world.CurrentTick,
                () => world.CurrentTick,
                _ => { },
                restored => world = restored);

            var listener = new HttpListener();
            listener.Prefixes.Add(CivisBridgeRuntime.Prefix);
            listener.Start();
            Console.Error.WriteLine("HEADLESS-BRIDGE-READY " + CivisBridgeRuntime.Prefix);

            while (true)
            {
                HttpListenerContext context = listener.GetContext();
                try
                {
                    string body = string.Empty;
                    if (context.Request.HasEntityBody)
                    {
                        using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
                        {
                            body = reader.ReadToEnd();
                        }
                    }

                    string path = context.Request.Url != null
                        ? context.Request.Url.AbsolutePath
                        : "/";
                    CivisBridgeResponse response = runtime.Handle(
                        new CivisBridgeRequest(context.Request.HttpMethod, path, body));
                    byte[] bytes = Encoding.UTF8.GetBytes(response.Json);
                    context.Response.StatusCode = response.StatusCode;
                    context.Response.ContentType = "application/json; charset=utf-8";
                    context.Response.ContentLength64 = bytes.Length;
                    using (Stream stream = context.Response.OutputStream)
                    {
                        stream.Write(bytes, 0, bytes.Length);
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("HEADLESS-BRIDGE-ERROR " + ex.Message);
                    context.Response.StatusCode = 500;
                    context.Response.Close();
                }
            }
        }
    }
}
