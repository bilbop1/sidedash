using Sidedash.Core.Dates;
using Sidedash.Core.Storage;

namespace Sidedash.App.Sources;

/// <summary>
/// Canvas calendar feed + US holidays + the user's dates, composed into one card. The poller's value is only the last good
/// Canvas items (<see cref="SchoolFeed"/>); holidays, dates and countdowns are composed against the clock on every post, so
/// midnight moves the countdowns and a Canvas outage never hides holidays, birthdays or new dates. A failed download keeps
/// the previous school items and the card says how old they are ("Canvas updated 2h ago"). The feed is only re-downloaded
/// when its own interval has passed, so a dates edit or the midnight refresh recomposes without a request.
/// </summary>
internal sealed class ComingUpSource
{
    private readonly SourceEnv _env;
    private SchoolFeed _school = SchoolFeed.Empty;
    private volatile bool _force;
    private volatile bool _feedAttempted;

    /// <summary>Home Assistant reminders merged into the card (completed in HA, so done.json does not apply to them).</summary>
    public Func<IReadOnlyList<ComingUpItem>> Reminders { get; set; } = () => [];

    /// <summary>True once the first Canvas download has finished (or there is no feed), so the full list is known.</summary>
    public bool FeedAttempted => _feedAttempted;

    public Poller<SchoolFeed> Poller { get; }

    public ComingUpSource(SourceEnv env)
    {
        _env = env;
        // The feed refreshes at the Canvas cadence; Poller.Kick re-posts after dates edits and at midnight.
        Poller = new Poller<SchoolFeed>(
            "comingUp", TimeSpan.FromSeconds(env.Config().CanvasIntervalSec), Fetch, env.Bridge, env.Time, Project);
    }

    /// <summary>Forget the cached feed so the next refresh downloads it (a new Canvas URL was saved).</summary>
    public void InvalidateFeed() => _force = true;

    private object? Project(SchoolFeed school, DateTimeOffset now)
    {
        var stale = TimeSpan.FromSeconds(Math.Max(_env.Config().CanvasIntervalSec, 5) * 2);
        return ComingUp.Build(school, DatesStore.Load(_env.DataDir), now, _env.Tz, stale, DoneStore.Ids(_env.DataDir), Reminders());
    }

    /// <summary>Every item in the window (no row cap, done.json applied): what the "Today" push lists from.</summary>
    public List<ComingUpItem> AllItems(DateTimeOffset now, IReadOnlyList<ComingUpItem> reminders) =>
        ComingUp.Items(_school, DatesStore.Load(_env.DataDir), now, _env.Tz, DoneStore.Ids(_env.DataDir), reminders);

    /// <summary>Hides a school item for good (the user confirmed "Done" on the dash) and re-posts the card.</summary>
    public void MarkDone(string id)
    {
        DoneStore.Add(_env.DataDir, id, _env.Time.GetUtcNow());
        Log.Info("coming up: item checked off");
        Poller.Kick();
    }

    private async Task<SchoolFeed> Fetch(CancellationToken ct)
    {
        var now = _env.Time.GetUtcNow();
        var feedAge = _school.At is { } at ? now - at : TimeSpan.MaxValue;
        var feedEvery = TimeSpan.FromSeconds(Math.Max(_env.Config().CanvasIntervalSec, 5));
        if (_force || feedAge >= feedEvery)
        {
            _force = false;
            await RefreshFeed(_env.Tz, now, ct);
            _feedAttempted = true;
        }
        return _school;
    }

    private async Task RefreshFeed(TimeZoneInfo tz, DateTimeOffset now, CancellationToken ct)
    {
        var url = _env.Secrets.Get("canvasFeedUrl");
        if (string.IsNullOrWhiteSpace(url))
        {
            _school = new SchoolFeed([], null, Configured: false);
            return;
        }

        try
        {
            if (url.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) url = "https://" + url["webcal://".Length..];
            using var resp = await _env.Http.GetAsync(url, ct);
            resp.EnsureSuccessStatusCode();
            var ics = await resp.Content.ReadAsStringAsync(ct);
            _school = new SchoolFeed(CanvasItems.From(Ics.Parse(ics, tz), tz), now, Configured: true);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Keep the last good items. Log status or type only: the exception text can contain the feed URL, which carries a token.
            Log.Info($"Canvas fetch failed: {Poller<int>.Describe(ex)}");
            _school = _school with { Configured = true };
        }
    }
}
