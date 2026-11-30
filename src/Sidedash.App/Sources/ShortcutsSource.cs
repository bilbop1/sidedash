using System.Diagnostics;
using Sidedash.App.Controls;
using Sidedash.Core.Common;
using Sidedash.Core.Lights;
using Sidedash.Core.Shortcuts;

namespace Sidedash.App.Sources;

/// <summary>
/// The keys under Now playing: mic mute, Sunshade, focus timer, screenshot. State is re-read every 10 s (mic can be
/// toggled elsewhere, Sunshade can start or quit) and posted whenever something changes. A 1 s timer exists only while the
/// focus timer runs, to catch its end. The Sunshade on/off state is what we last sent and lives in memory only.
/// </summary>
internal sealed class ShortcutsSource : IDisposable
{
    private static readonly TimeSpan StatePoll = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan JustEndedFor = TimeSpan.FromSeconds(3);

    private readonly SourceEnv _env;
    private readonly HaClient _ha;
    private readonly Action _openSettings;
    private readonly FocusTimer _focus = new();
    private readonly Lock _gate = new();
    private readonly System.Threading.Timer _poll;
    private readonly System.Threading.Timer _focusTick;
    private readonly System.Threading.Timer _clearEnded;
    private bool _micMuted;
    private bool _sunshadeAvailable;
    private bool _sunshadeOn;
    private bool _justEnded;
    private string _lastPosted = "";

    public ShortcutsSource(SourceEnv env, HaClient ha, Action openSettings)
    {
        _env = env;
        _ha = ha;
        _openSettings = openSettings;
        _poll = new System.Threading.Timer(_ => Refresh());
        _focusTick = new System.Threading.Timer(_ => CheckFocusEnd());
        _clearEnded = new System.Threading.Timer(_ => { lock (_gate) _justEnded = false; Post(); });
    }

    public void Register(CommandRouter router)
    {
        router.Register("mic.toggle", _ =>
        {
            try { var muted = MicMute.Toggle(); lock (_gate) _micMuted = muted; }
            catch (Exception ex) { Log.Error("mic toggle failed", ex); }
            Post();
        });
        router.Register("sunshade.toggle", _ => ToggleSunshade());
        router.Register("focus.toggle", async _ => await ToggleFocus());
        router.Register("screenshot", _ => Screenshot());
    }

    public void Start()
    {
        Refresh();
        _poll.Change(StatePoll, StatePoll);
    }

    /// <summary>Re-read mic and Sunshade, post if anything differs from the last post.</summary>
    private void Refresh()
    {
        try { var muted = MicMute.IsMuted(); lock (_gate) _micMuted = muted; }
        catch (Exception ex) { Log.Error("mic state unavailable", ex); }
        var running = SunshadeRunning();
        lock (_gate)
        {
            _sunshadeAvailable = running;
            if (!running) _sunshadeOn = false; // a fresh Sunshade starts in its default state, not whatever we last sent
        }
        Post();
    }

    private static bool SunshadeRunning()
    {
        var procs = Process.GetProcessesByName("Sunglasses");
        var any = procs.Length > 0;
        foreach (var p in procs) p.Dispose();
        return any;
    }

    private void ToggleSunshade()
    {
        var c = _env.Config();
        if (string.IsNullOrWhiteSpace(c.SunshadeOnHotkey))
        {
            _openSettings();
            return;
        }

        bool on;
        lock (_gate) on = _sunshadeOn;
        var text = on ? c.SunshadeOffHotkey : c.SunshadeOnHotkey;
        if (!Hotkey.TryParse(text, out var key))
        {
            Log.Info("sunshade hotkey in config.json is not valid");
            _openSettings();
            return;
        }

        KeySender.Send(key);
        lock (_gate) _sunshadeOn = !on;
        Post();
    }

    private async Task ToggleFocus()
    {
        var c = _env.Config();
        bool started;
        lock (_gate)
        {
            _focus.Toggle(_env.Time.GetUtcNow(), TimeSpan.FromMinutes(Math.Max(1, c.FocusMinutes)));
            started = _focus.EndsAt is not null;
            _justEnded = false;
            _focusTick.Change(started ? TimeSpan.FromSeconds(1) : Timeout.InfiniteTimeSpan,
                started ? TimeSpan.FromSeconds(1) : Timeout.InfiniteTimeSpan);
        }
        Post();

        if (started && !string.IsNullOrWhiteSpace(c.FocusScene))
        {
            var r = await _ha.Call(HaCommands.Scene(c.FocusScene));
            if (!r.Ok) Log.Info($"focus scene failed: {r.Problem}");
        }
    }

    private void CheckFocusEnd()
    {
        bool ended;
        lock (_gate)
        {
            ended = _focus.CheckEnded(_env.Time.GetUtcNow());
            if (!ended) return;
            _justEnded = true;
            Log.Info("focus timer ended");
            _focusTick.Change(Timeout.Infinite, Timeout.Infinite);
            _clearEnded.Change(JustEndedFor, Timeout.InfiniteTimeSpan);
        }
        Post();
    }

    private static void Screenshot()
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error("screenshot: could not start the snipping overlay", ex);
        }
    }

    /// <summary>Builds the card, drops it if nothing changed since the last post, else posts it. All under the gate so posts stay ordered.</summary>
    private void Post()
    {
        lock (_gate)
        {
            var data = new ShortcutsCard(_micMuted, _sunshadeAvailable, _sunshadeOn, _focus.EndsAt, _justEnded,
                Math.Max(1, _env.Config().FocusMinutes));
            var sig = System.Text.Json.JsonSerializer.Serialize(data);
            if (sig == _lastPosted) return;
            _lastPosted = sig;
            _env.Bridge.Post(new CardMessage("shortcuts", data, _env.Time.GetUtcNow(), false, null));
        }
    }

    public void Dispose()
    {
        _poll.Dispose();
        _focusTick.Dispose();
        _clearEnded.Dispose();
    }
}
