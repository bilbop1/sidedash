using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Sidedash.Core.Common;

namespace Sidedash.App.Sources;

/// <summary>
/// Watches <see cref="MediaSource"/> for Spotify tracks, finds the official music video ID on YouTube
/// via fast <c>yt-dlp --flat-playlist</c> (~1.3s), and posts it to the page.
/// Playback runs in a YouTube embed whose UI/vignette are stripped at the WebView2 frame level
/// (zero 403 mid-stream errors, full 1080p, direct &lt;video&gt; PLL lip-sync).
/// </summary>
internal sealed class MusicVideoSource : IDisposable
{
    private static readonly TimeSpan HitTtl = TimeSpan.FromHours(12);
    private static readonly TimeSpan MissTtl = TimeSpan.FromHours(6);
    private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(10);

    private static readonly string[] RejectWords =
    [
        "lyric", "lyrics", "audio", "karaoke", "reaction", "cover",
        "instrumental", "sped up", "slowed", "reverb", "1 hour", "8d audio", "nightcore",
        "amv", "gmv", "fan made", "fan-made", "fanmade", "rick and morty", "anime", "edit",
        "og version", "snippet", "unreleased", "livestream", "ig live", "visualizer", "visualiser"
    ];

    private sealed record CachedVideo(string? VideoId, string? VideoTitle, DateTimeOffset ExpiresAt);
    public sealed record MusicVideoCard(string TrackKey, string VideoId, string VideoTitle);

    private readonly Bridge _bridge;
    private readonly string? _ytDlpPath;
    private readonly ConcurrentDictionary<string, CachedVideo> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    private CancellationTokenSource? _inflight;
    private string _currentKey = "";
    private bool _disposed;

    public MusicVideoSource(Bridge bridge)
    {
        _bridge = bridge;
        _ytDlpPath = FindYtDlp();
        if (_ytDlpPath is null)
            Log.Info("musicVideo: yt-dlp not found; music video lookup disabled");
        else
            Log.Info("musicVideo: using " + _ytDlpPath);
    }

    public void OnMediaChanged(MediaCard? card)
    {
        if (_disposed || _ytDlpPath is null) return;

        var isSpotify = card is not null
            && string.Equals(card.App, "Spotify", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(card.Title);

        if (!isSpotify || card is null)
        {
            CancelAndClear();
            return;
        }

        var key = TrackKey(card.Artist, card.Title);
        if (key == _currentKey) return;

        CancellationToken ct;
        lock (_gate)
        {
            if (_disposed || key == _currentKey) return;
            _currentKey = key;
            _inflight?.Cancel();
            _inflight?.Dispose();
            _inflight = new CancellationTokenSource();
            ct = _inflight.Token;
        }

        if (_cache.TryGetValue(key, out var cached) && cached.ExpiresAt > DateTimeOffset.UtcNow)
        {
            if (cached.VideoId is not null)
                _bridge.Post(new CardMessage("musicVideo", new MusicVideoCard(key, cached.VideoId, cached.VideoTitle ?? ""), DateTimeOffset.UtcNow, false, null));
            else
                _bridge.Post(new CardMessage("musicVideo", null, null, false, null));
            return;
        }

        _ = ResolveAsync(key, card.Artist, card.Title, card.DurationSec, ct);
    }

    private void CancelAndClear()
    {
        lock (_gate)
        {
            if (_currentKey.Length == 0) return;
            _currentKey = "";
            _inflight?.Cancel();
            _inflight?.Dispose();
            _inflight = null;
        }
        _bridge.Post(new CardMessage("musicVideo", null, null, false, null));
    }

    private async Task ResolveAsync(string key, string artist, string title, double durationSec, CancellationToken ct)
    {
        try
        {
            var sw = Stopwatch.StartNew();
            var query = string.IsNullOrWhiteSpace(artist)
                ? $"{title} official music video"
                : $"{artist} {title} official music video";

            var searchOut = await RunYtDlpAsync(
                ["--flat-playlist", "--no-warnings", "--ignore-errors", "--dump-json", "ytsearch5:" + query],
                SearchTimeout, ct).ConfigureAwait(false);
            if (ct.IsCancellationRequested || _disposed) return;

            var match = PickBestVideoId(searchOut, artist, title, durationSec);
            if (match is null)
            {
                _cache[key] = new CachedVideo(null, null, DateTimeOffset.UtcNow + MissTtl);
                Log.Info($"musicVideo: no official music video for '{artist} - {title}' ({sw.ElapsedMilliseconds}ms)");
                lock (_gate) { if (ct.IsCancellationRequested || _disposed || _currentKey != key) return; }
                _bridge.Post(new CardMessage("musicVideo", null, null, false, null));
                return;
            }

            _cache[key] = new CachedVideo(match.VideoId, match.VideoTitle, DateTimeOffset.UtcNow + HitTtl);
            Log.Info($"musicVideo: matched '{artist} - {title}' -> {match.VideoId} in {sw.ElapsedMilliseconds}ms");

            lock (_gate)
            {
                if (ct.IsCancellationRequested || _disposed || _currentKey != key) return;
            }
            _bridge.Post(new CardMessage("musicVideo", new MusicVideoCard(key, match.VideoId, match.VideoTitle), DateTimeOffset.UtcNow, false, null));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Error($"musicVideo: lookup failed for '{artist} - {title}'", ex);
        }
    }

    private async Task<string> RunYtDlpAsync(string[] args, TimeSpan timeoutSpan, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(timeoutSpan);

        var psi = new ProcessStartInfo
        {
            FileName = _ytDlpPath!,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            CreateNoWindow = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start yt-dlp");
        var stdoutTask = proc.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderrTask = proc.StandardError.ReadToEndAsync(timeout.Token);

        try
        {
            await proc.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            return await stdoutTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
            throw;
        }
    }

    private sealed record MatchResult(string VideoId, string VideoTitle, int Score);

    private static MatchResult? PickBestVideoId(string ndjson, string artist, string trackTitle, double trackDurationSec)
    {
        if (string.IsNullOrWhiteSpace(ndjson)) return null;

        var trackLower = trackTitle.ToLowerInvariant();
        var artistLower = artist.ToLowerInvariant();
        var artistClean = StripPunctuation(artistLower);
        var trackClean = StripPunctuation(StripBrackets(trackLower));
        var allowLive = trackLower.Contains("live");
        var allowRemix = trackLower.Contains("remix");

        MatchResult? best = null;

        foreach (var rawLine in ndjson.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!rawLine.StartsWith('{')) continue;
            try
            {
                using var doc = JsonDocument.Parse(rawLine);
                var root = doc.RootElement;

                var id = root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String ? idEl.GetString() ?? "" : "";
                var vTitle = root.TryGetProperty("title", out var tEl) && tEl.ValueKind == JsonValueKind.String ? tEl.GetString() ?? "" : "";
                var channel = root.TryGetProperty("channel", out var cEl) && cEl.ValueKind == JsonValueKind.String ? cEl.GetString() ?? "" : "";
                var duration = root.TryGetProperty("duration", out var dEl) && dEl.ValueKind == JsonValueKind.Number ? dEl.GetDouble() : 0;
                var views = root.TryGetProperty("view_count", out var vEl) && vEl.ValueKind == JsonValueKind.Number ? vEl.GetInt64() : 0;

                if (id.Length < 6 || string.IsNullOrWhiteSpace(vTitle) || duration < 45 || duration > 720) continue;

                var vt = vTitle.ToLowerInvariant();
                var ch = channel.ToLowerInvariant();
                var vtClean = StripPunctuation(vt);
                var chClean = StripPunctuation(ch);
                var artistCompact = artistClean.Replace(" ", "");
                var trackCompact = trackClean.Replace(" ", "");
                var vtCompact = vtClean.Replace(" ", "");
                var chCompact = chClean.Replace(" ", "");

                // Must actually match the artist (in title or channel) AND the track name (ignoring spaces/punctuation).
                if (artistCompact.Length >= 2 && !vtCompact.Contains(artistCompact) && !chCompact.Contains(artistCompact)) continue;
                if (trackCompact.Length >= 2 && !vtCompact.Contains(trackCompact)) continue;

                var rejected = false;
                foreach (var bad in RejectWords)
                {
                    if (vt.Contains(bad) && !trackLower.Contains(bad)) { rejected = true; break; }
                }
                if (rejected) continue;
                if (!allowLive && (vt.Contains(" live ") || vt.Contains("(live") || vt.Contains("[live"))) continue;
                if (!allowRemix && vt.Contains("remix")) continue;
                if (ch.EndsWith(" - topic", StringComparison.OrdinalIgnoreCase)) continue;

                var isOfficialChannel = ch.Contains("vevo")
                    || (artistCompact.Length >= 2 && (chCompact == artistCompact
                        || chCompact == artistCompact + "vevo"
                        || chCompact == artistCompact + "official"
                        || chCompact == artistCompact + "music"));
                var isExplicitOfficial = vt.Contains("official music video") || vt.Contains("official video");
                var maxDiff = (isExplicitOfficial || isOfficialChannel) ? 210 : 65;

                if (trackDurationSec > 30 && Math.Abs(duration - trackDurationSec) > maxDiff) continue;

                // On an official artist channel, a bare-title upload (e.g. "EARFQUAKE") is a real music video if it has
                // intro/outro duration difference (>=5s) or viral views (>=10M), filtering out static Art Tracks.
                var likelyRealArtistUpload = isOfficialChannel
                    && ((artistCompact.Length >= 2 && vtCompact.Contains(artistCompact))
                        || (trackDurationSec > 30 && Math.Abs(duration - trackDurationSec) >= 5)
                        || views >= 10_000_000);

                var score = 0;
                if (vt.Contains("official music video")) score += 50;
                else if (vt.Contains("official video")) score += 45;
                else if (vt.Contains("music video") && isOfficialChannel) score += 35;
                else if (ch.Contains("vevo")) score += 25;
                else if (likelyRealArtistUpload) score += 25;
                else continue;

                if (ch.Contains("vevo")) score += 15;
                if (!string.IsNullOrWhiteSpace(artistLower) && (vt.Contains(artistLower) || ch.Contains(artistLower))) score += 10;
                if (trackDurationSec > 30)
                {
                    var diff = Math.Abs(duration - trackDurationSec);
                    if (diff <= 15) score += 15;
                    else if (diff <= 35) score += 8;
                }

                if (best is null || score > best.Score)
                    best = new MatchResult(id, vTitle, score);
            }
            catch (JsonException) { }
        }

        return best;
    }

    private static string StripBrackets(string s)
    {
        var idx = s.IndexOfAny(['(', '[']);
        return idx > 0 ? s[..idx] : s;
    }

    private static string StripPunctuation(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        bool prevSpace = true;
        foreach (var c in s)
        {
            if (char.IsLetterOrDigit(c) || c == '$')
            {
                sb.Append(c);
                prevSpace = false;
            }
            else if (!prevSpace)
            {
                sb.Append(' ');
                prevSpace = true;
            }
        }
        return sb.ToString().Trim();
    }

    private static string TrackKey(string artist, string title) =>
        $"{artist.Trim()}\u001f{title.Trim()}";

    private static string? FindYtDlp()
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir.Trim(), "yt-dlp.exe");
            if (File.Exists(candidate)) return candidate;
        }
        var localPy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Programs\Python\Python312\Scripts\yt-dlp.exe");
        return File.Exists(localPy) ? localPy : null;
    }

    public void Dispose()
    {
        _disposed = true;
        lock (_gate)
        {
            _inflight?.Cancel();
            _inflight?.Dispose();
            _inflight = null;
        }
    }
}
