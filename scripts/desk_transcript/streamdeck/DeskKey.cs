using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// Native Windows Stream Deck SDK v2 plugin. No shell, profile API, audio or clipboard access.
internal sealed class DeskKey
{
    internal const string ActionId = "org.bilbop.desktranscript.copy";
    internal const int HoldMs = 450;
    internal static readonly string Home = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskTranscript");

    internal sealed class Status
    {
        public double updated { get; set; }
        public string state { get; set; }
        public int seconds { get; set; }

        internal string Label(double now)
        {
            if (double.IsNaN(updated) || updated > now + 1 || now - updated > 8) return "Off";
            switch (state)
            {
                case "ready":
                case "buffering":
                    if (seconds >= 120) return "Copy 2m";
                    return Math.Max(0, seconds) + " / 120";
                case "paused": return "Paused";
                case "copying": return "Working";
                case "error": return "Check";
                default: return "Off";
            }
        }
    }

    internal sealed class KeyEvent
    {
        public string @event { get; set; }
        public string context { get; set; }
        public string action { get; set; }
    }

    private readonly Dictionary<string, string> shown = new Dictionary<string, string>();
    private readonly Dictionary<string, long> pressed = new Dictionary<string, long>();
    private readonly Func<string> getLabel;
    private readonly Func<bool, bool> launch;
    private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 65536 };
    private long lastCommand = -350;

    internal DeskKey(Func<string> getLabel, Func<bool, bool> launch)
    {
        this.getLabel = getLabel;
        this.launch = launch;
    }

    internal static string ReadLabel()
    {
        try
        {
            var path = Path.Combine(Home, "status.json");
            var status = new JavaScriptSerializer { MaxJsonLength = 8192 }
                .Deserialize<Status>(File.ReadAllText(path));
            return status.Label(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0);
        }
        catch (Exception) { return "Off"; } // Missing, being replaced, or invalid.
    }

    internal static ProcessStartInfo StartInfo(bool menu)
    {
        return new ProcessStartInfo(Path.Combine(Home, "DeskTranscript.exe"), menu ? "menu" : "copy 2")
        {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Home
        };
    }

    private static bool Launch(bool menu)
    {
        try
        {
            var info = StartInfo(menu);
            if (!File.Exists(info.FileName)) return false;
            using (var child = Process.Start(info)) return child != null;
        }
        catch (Exception) { return false; }
    }

    // Decide on release so a lost keyUp cannot cause the menu to open by itself.
    internal bool Handle(string message, long now)
    {
        var key = json.Deserialize<KeyEvent>(message);
        if (key == null || key.action != ActionId || string.IsNullOrEmpty(key.context)) return true;
        string id = key.context;
        switch (key.@event)
        {
            case "willAppear":
                shown[id] = null;
                pressed.Remove(id);
                break;
            case "willDisappear":
                shown.Remove(id);
                pressed.Remove(id);
                break;
            case "keyDown":
                if (shown.ContainsKey(id) && !pressed.ContainsKey(id)) pressed[id] = now;
                break;
            case "keyUp":
                long start;
                if (!pressed.TryGetValue(id, out start)) break;
                pressed.Remove(id);
                if (now < start || now - start > 15000 || now - lastCommand < 350) break;
                bool menu = now - start >= HoldMs;
                if (!menu && getLabel() != "Copy 2m") return false;
                lastCommand = now;
                return launch(menu);
        }
        return true;
    }

    internal IEnumerable<object> Refresh()
    {
        if (shown.Count == 0) yield break;
        string label = getLabel();
        foreach (string id in new List<string>(shown.Keys))
        {
            if (shown[id] == label) continue;
            shown[id] = label;
            yield return new { @event = "setTitle", context = id, payload = new { title = label, target = 0 } };
        }
    }

    private async Task Send(ClientWebSocket socket, object packet)
    {
        var bytes = new ArraySegment<byte>(Encoding.UTF8.GetBytes(json.Serialize(packet)));
        using (var timeout = new CancellationTokenSource(3000))
            await socket.SendAsync(bytes, WebSocketMessageType.Text, true, timeout.Token);
    }

    private static async Task<string> Receive(ClientWebSocket socket)
    {
        var data = new byte[65536];
        int offset = 0;
        while (offset < data.Length)
        {
            var r = await socket.ReceiveAsync(new ArraySegment<byte>(data, offset, data.Length - offset),
                CancellationToken.None);
            if (r.MessageType != WebSocketMessageType.Text) return null;
            offset += r.Count;
            if (r.EndOfMessage) return Encoding.UTF8.GetString(data, 0, offset);
        }
        return null;
    }

    private async Task Run(int port, string uuid)
    {
        var clock = Stopwatch.StartNew();
        using (var socket = new ClientWebSocket())
        {
            socket.Options.Proxy = null;
            using (var timeout = new CancellationTokenSource(5000))
                await socket.ConnectAsync(new Uri("ws://127.0.0.1:" + port), timeout.Token);
            await Send(socket, new { @event = "registerPlugin", uuid = uuid });
            Task<string> next = Receive(socket);
            while (socket.State == WebSocketState.Open)
            {
                if (shown.Count == 0 || await Task.WhenAny(next, Task.Delay(1000)) == next)
                {
                    string message = await next;
                    if (message == null) return;
                    if (!Handle(message, clock.ElapsedMilliseconds))
                    {
                        string id = json.Deserialize<KeyEvent>(message).context;
                        await Send(socket, new { @event = "showAlert", context = id });
                    }
                    next = Receive(socket);
                }
                foreach (object change in Refresh()) await Send(socket, change);
            }
        }
    }

    public static int Main(string[] args)
    {
        try
        {
            var options = new Dictionary<string, string>();
            for (int i = 0; i + 1 < args.Length; i += 2) options[args[i]] = args[i + 1];
            int port;
            if (!int.TryParse(options["-port"], out port) || port < 1 || port > 65535 ||
                options["-registerEvent"] != "registerPlugin" || string.IsNullOrWhiteSpace(options["-pluginUUID"]))
                return 2;
            new DeskKey(ReadLabel, Launch).Run(port, options["-pluginUUID"]).GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception) { return 1; } // Socket lifetime is owned by Stream Deck. No reconnect loop.
    }
}
