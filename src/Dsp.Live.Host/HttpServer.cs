using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using BepInEx.Logging;
using Dsp.Live.Protocol;

namespace Dsp.Live.Host
{
    /// <summary>
    /// Serves the tools on this machine only: POST /mcp with the bearer token, and GET /health without one.
    /// </summary>
    internal sealed class HttpServer : IDisposable
    {
        private readonly HttpListener _listener = new HttpListener();
        private readonly McpEndpoint _endpoint;
        private readonly Func<string> _health;
        private readonly ManualLogSource _log;
        private readonly string _authorization;

        public HttpServer(int port, string token, McpEndpoint endpoint, Func<string> health, ManualLogSource log)
        {
            _endpoint = endpoint;
            _health = health;
            _log = log;
            _authorization = $"Bearer {token}";
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        }

        public void Start()
        {
            _listener.Start();
            new Thread(Listen) { IsBackground = true, Name = "live control" }.Start();
        }

        public void Dispose()
        {
            _listener.Close();
        }

        private void Listen()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = _listener.GetContext();
                }
                catch (Exception e) when (e is HttpListenerException || e is ObjectDisposedException)
                {
                    return;
                }
                ThreadPool.QueueUserWorkItem(_ => Serve(context));
            }
        }

        private void Serve(HttpListenerContext context)
        {
            try
            {
                var (status, body) = Answer(context.Request);
                var bytes = Encoding.UTF8.GetBytes(body);
                context.Response.StatusCode = status;
                context.Response.ContentType = "application/json";
                context.Response.ContentLength64 = bytes.Length;
                context.Response.OutputStream.Write(bytes, 0, bytes.Length);
                context.Response.Close();
            }
            catch (Exception e)
            {
                // An exception that leaves a pool thread would end the game.
                _log.LogWarning($"A request got no answer: {e}");
            }
        }

        private (int Status, string Body) Answer(HttpListenerRequest request)
        {
            var path = request.Url.AbsolutePath;
            if (path == "/health" && request.HttpMethod == "GET")
            {
                return (200, _health());
            }
            if (path != "/mcp")
            {
                return (404, "{\"error\":\"There is /mcp and /health\"}");
            }
            if (!Same(request.Headers["Authorization"], _authorization))
            {
                return (401, "{\"error\":\"The bearer token is missing or wrong\"}");
            }
            if (request.HttpMethod != "POST")
            {
                return (405, "{\"error\":\"POST a message here\"}");
            }
            using var reader = new StreamReader(request.InputStream, Encoding.UTF8);
            var reply = _endpoint.Handle(reader.ReadToEnd());
            return reply == null ? (202, "") : (200, reply);
        }

        /// <summary>Compares in the same time wherever the texts differ.</summary>
        private static bool Same(string? given, string expected)
        {
            if (given == null || given.Length != expected.Length)
            {
                return false;
            }
            var difference = 0;
            for (var i = 0; i < expected.Length; i++)
            {
                difference |= given[i] ^ expected[i];
            }
            return difference == 0;
        }
    }
}
