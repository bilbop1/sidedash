using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Sidedash.Core.Common;
using Windows.Media.Control;

namespace Sidedash.App.Sources;

/// <summary>
/// Now playing, from the Windows media session (Spotify, browsers, anything that shows in the volume flyout).
/// Posts when the session reports a change plus every 5 s while playing (the page interpolates progress between posts).
/// Art is a 96x96 PNG data URI, re-encoded only when the track changes.
/// </summary>
internal sealed class MediaSource : IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan WhilePlaying = TimeSpan.FromSeconds(5);

    private readonly Bridge _bridge;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly System.Threading.Timer _tick;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private int _pending;
    private string _artKey = "";
    private string? _art;
    private bool _disposed;

    /// <summary>Raised whenever the current media session state is published (null when no session).</summary>
    public event Action<MediaCard?>? Changed;

    public MediaSource(Bridge bridge, TimeProvider time)
    {
        _bridge = bridge;
        _time = time;
        _tick = new System.Threading.Timer(_ => Schedule());
    }

    public void Register(CommandRouter router)
    {
        router.Register("media.prev", async _ => await Control(s => s.TrySkipPreviousAsync().AsTask()));
        router.Register("media.playpause", async _ => await Control(s => s.TryTogglePlayPauseAsync().AsTask()));
        router.Register("media.next", async _ => await Control(s => s.TrySkipNextAsync().AsTask()));
    }

    public async Task Start()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => Schedule();
            Schedule();
        }
        catch (Exception ex)
        {
            Log.Error("media: session manager unavailable", ex);
            _bridge.Post(new CardMessage("media", null, null, false, null));
        }
    }

    private async Task Control(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> action)
    {
        var s = _manager?.GetCurrentSession();
        if (s is null) return;
        await action(s);
        await Task.Delay(300);
        Schedule();
    }

    /// <summary>Coalesces bursts of change events into one publish.</summary>
    private void Schedule()
    {
        if (_disposed || Interlocked.Exchange(ref _pending, 1) == 1) return;
        _ = Task.Delay(Debounce).ContinueWith(async _ =>
        {
            Volatile.Write(ref _pending, 0);
            await Publish();
        }, TaskScheduler.Default).Unwrap();
    }

    private async Task Publish()
    {
        if (_disposed) return;
        await _gate.WaitAsync();
        try
        {
            var current = _manager?.GetCurrentSession();
            if (!ReferenceEquals(current, _session)) Rebind(current);
            if (current is null)
            {
                _tick.Change(Timeout.Infinite, Timeout.Infinite);
                _bridge.Post(new CardMessage("media", null, null, false, null));
                Changed?.Invoke(null);
                return;
            }

            var props = await current.TryGetMediaPropertiesAsync();
            var playback = current.GetPlaybackInfo();
            var tl = current.GetTimelineProperties();
            var playing = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            var duration = Math.Max(0, (tl.EndTime - tl.StartTime).TotalSeconds);
            var position = Math.Max(0, (tl.Position - tl.StartTime).TotalSeconds);
            if (playing) position += Math.Max(0, (_time.GetUtcNow() - tl.LastUpdatedTime).TotalSeconds); // apps report position only now and then
            if (duration > 0) position = Math.Min(position, duration);

            var art = await ArtFor(props);
            var now = _time.GetUtcNow();
            var card = new MediaCard(props.Title ?? "", props.Artist ?? "", AppName(current.SourceAppUserModelId), position, duration, playing, art);
            _bridge.Post(new CardMessage("media", card, now, false, null));
            Changed?.Invoke(card);

            _tick.Change(playing ? WhilePlaying : Timeout.InfiniteTimeSpan, playing ? WhilePlaying : Timeout.InfiniteTimeSpan);
        }
        catch (Exception ex)
        {
            Log.Error("media: update failed", ex);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Rebind(GlobalSystemMediaTransportControlsSession? next)
    {
        if (_session is { } old)
        {
            old.MediaPropertiesChanged -= OnChanged;
            old.PlaybackInfoChanged -= OnChanged;
            old.TimelinePropertiesChanged -= OnChanged;
        }
        _session = next;
        if (next is null) return;
        next.MediaPropertiesChanged += OnChanged;
        next.PlaybackInfoChanged += OnChanged;
        next.TimelinePropertiesChanged += OnChanged;
    }

    private void OnChanged(GlobalSystemMediaTransportControlsSession s, object _) => Schedule();

    private async Task<string?> ArtFor(GlobalSystemMediaTransportControlsSessionMediaProperties props)
    {
        var key = $"{props.Title}\u001f{props.Artist}\u001f{props.AlbumTitle}";
        if (key == _artKey && _art is not null) return _art;
        if (key != _artKey) { _artKey = key; _art = null; }
        if (props.Thumbnail is null) return null;

        try
        {
            using var winrt = await props.Thumbnail.OpenReadAsync();
            using var ms = new MemoryStream();
            await winrt.AsStreamForRead().CopyToAsync(ms);
            if (ms.Length == 0) return null;
            ms.Position = 0;
            _art = Encode(ms);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Log.Error("media: art decode failed", ex);
        }
        return _art;
    }

    /// <summary>Center-crops to a square and scales to 96x96.</summary>
    private static string Encode(Stream image)
    {
        using var src = new Bitmap(image);
        var side = Math.Min(src.Width, src.Height);
        using var dst = new Bitmap(96, 96);
        using (var g = Graphics.FromImage(dst))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, new Rectangle(0, 0, 96, 96),
                new Rectangle((src.Width - side) / 2, (src.Height - side) / 2, side, side), GraphicsUnit.Pixel);
        }
        using var png = new MemoryStream();
        dst.Save(png, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(png.ToArray());
    }

    /// <summary>"SpotifyAB.SpotifyMusic_xyz!Spotify" or "Spotify.exe" to "Spotify".</summary>
    internal static string AppName(string? aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid)) return "";
        var id = aumid.Contains('!') ? aumid[(aumid.LastIndexOf('!') + 1)..] : aumid;
        if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) id = id[..^4];
        var lower = id.ToLowerInvariant();
        if (lower.Contains("spotify")) return "Spotify";
        if (lower.Contains("msedge")) return "Edge";
        if (lower.Contains("chrome")) return "Chrome";
        if (lower.Contains("firefox")) return "Firefox";
        return id.Length == 0 ? "" : char.ToUpperInvariant(id[0]) + id[1..];
    }

    public void Dispose()
    {
        _disposed = true;
        _tick.Dispose();
        if (_session is { } s)
        {
            s.MediaPropertiesChanged -= OnChanged;
            s.PlaybackInfoChanged -= OnChanged;
            s.TimelinePropertiesChanged -= OnChanged;
        }
    }
}
