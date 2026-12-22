using System.Net;
using System.Net.Sockets;

namespace Sniplake.Preview;

/// <summary>
/// Serves <c>mermaid.min.js</c> (a public MIT script that ships next to the app) on the loopback address, so a preview page can
/// load it with an ordinary script tag. A page given to the web view as text has no address of its own, so it cannot read a
/// file from disk, and the script (several MB) is too large to write into every page. Nothing else is served: any other
/// path gets "not found", and the server listens on 127.0.0.1 only.
/// </summary>
public static class MermaidScriptServer
{
    private const string ScriptName = "mermaid.min.js";

    private static readonly object Gate = new();
    private static string? _url;
    private static bool _tried;

    /// <summary>Where the page can load Mermaid from, or null when the script is missing or the server could not start.</summary>
    public static string? ScriptUrl
    {
        get
        {
            lock (Gate)
            {
                if (!_tried)
                {
                    _tried = true;
                    _url = Start();
                }

                return _url;
            }
        }
    }

    private static string? Start()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Assets", "mermaid", ScriptName);
        if (!File.Exists(file))
        {
            return null;
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var port = FreePort();
            var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            try
            {
                listener.Start();
            }
            catch (Exception ex) when (ex is HttpListenerException or SocketException)
            {
                listener.Close();
                continue; // the port was taken in the meantime
            }

            _ = Task.Run(() => ServeAsync(listener, file));
            return $"http://127.0.0.1:{port}/{ScriptName}";
        }

        return null;
    }

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private static async Task ServeAsync(HttpListener listener, string file)
    {
        var script = await File.ReadAllBytesAsync(file);
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            try
            {
                var response = context.Response;
                if (context.Request.HttpMethod == "GET" && context.Request.Url?.AbsolutePath == "/" + ScriptName)
                {
                    response.ContentType = "text/javascript";
                    response.Headers["Cache-Control"] = "max-age=86400";
                    response.ContentLength64 = script.Length;
                    await response.OutputStream.WriteAsync(script);
                }
                else
                {
                    response.StatusCode = 404;
                }

                response.Close();
            }
            catch (Exception ex) when (ex is HttpListenerException or IOException or ObjectDisposedException)
            {
                // the page was closed while the script was being sent
            }
        }
    }
}
