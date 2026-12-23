using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Dalamud.Bindings.ImGui;

namespace SubmarineEtaPlanner.UiPreview;

/// <summary>Streams the window to a local browser page and forwards its mouse and keyboard. Listens on localhost only.</summary>
internal static class LiveServer
{
    internal static void Run(PreviewHost host, int port)
    {
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        Console.WriteLine($"UI preview: http://localhost:{port}/  (Ctrl+C to stop)");
        var input = new ConcurrentQueue<string>();
        var gate = new object();
        byte[] latest = [];
        var version = 0;
        (int Width, int Height) dimensions = default;

        new Thread(() =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                try { context = listener.GetContext(); }
                catch (HttpListenerException) { return; }
                ThreadPool.QueueUserWorkItem(_ => Serve(context));
            }
        }) { IsBackground = true }.Start();

        void Serve(HttpListenerContext context)
        {
            var response = context.Response;
            try
            {
                switch (context.Request.Url!.AbsolutePath)
                {
                    case "/input":
                        using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
                            foreach (var line in reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries)) input.Enqueue(line);
                        response.StatusCode = 204;
                        break;
                    case "/frame":
                        var seen = int.Parse(context.Request.QueryString["seen"] ?? "0", CultureInfo.InvariantCulture);
                        byte[] body;
                        lock (gate)
                        {
                            // Hold the request until something on screen changes.
                            if (seen == version) Monitor.Wait(gate, 1000);
                            response.Headers["X-Version"] = version.ToString(CultureInfo.InvariantCulture);
                            response.Headers["X-Size"] = $"{dimensions.Width}x{dimensions.Height}";
                            body = seen == version ? [] : latest;
                        }
                        response.OutputStream.Write(body);
                        break;
                    default:
                        response.ContentType = "text/html; charset=utf-8";
                        response.OutputStream.Write(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "live.html")));
                        break;
                }
            }
            catch (Exception ex) when (ex is HttpListenerException or IOException) { }
            finally { response.Close(); }
        }

        uint[]? previous = null;
        while (true)
        {
            while (input.TryDequeue(out var line)) Apply(host, line.Split(' ', 2));
            host.Frame();
            var pixels = host.Pixels();
            if (previous is null || !pixels.AsSpan().SequenceEqual(previous))
            {
                lock (gate)
                {
                    latest = MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray();
                    dimensions = (host.Width, host.Height);
                    version++;
                    Monitor.PulseAll(gate);
                }
                previous = pixels;
            }
            Thread.Sleep(15);
        }
    }

    private static void Apply(PreviewHost host, string[] message)
    {
        var io = ImGui.GetIO();
        float[] Numbers() => message[1].Split(' ').Select(value => float.Parse(value, CultureInfo.InvariantCulture)).ToArray();
        switch (message[0])
        {
            case "move" when Numbers() is [var x, var y]: host.MoveMouse(new Vector2(x, y)); break;
            // Give ImGui a frame between press and release, or a quick click is lost.
            case "down": io.AddMouseButtonEvent(int.Parse(message[1]), true); host.Frame(); break;
            case "up": io.AddMouseButtonEvent(int.Parse(message[1]), false); host.Frame(); break;
            case "wheel": io.AddMouseWheelEvent(0, Numbers()[0]); break;
            case "text": io.AddInputCharacters(message[1]); break;
            case "size" when Numbers() is [var width, var height]: host.Resize(new Vector2(width, height)); break;
            case "key":
                var pressed = message[1][0] == '+';
                if (Enum.TryParse<ImGuiKey>(message[1][1..], out var key)) io.AddKeyEvent(key, pressed);
                break;
        }
    }
}
