using Sidedash.Core.Lights;
using Sidedash.Core.Push;

namespace Sidedash.App.Sources;

/// <summary>
/// Once a day from <c>pushHour</c> (8 AM local by default) sends one "Today" push listing every Coming up item due today,
/// through Home Assistant's <c>script.phone_push</c> (Pushover, with ntfy as fallback). Checked every minute, so a PC that was off or asleep at 8 sends
/// as soon as Sidedash runs, any time before midnight. The date is stored in push-state.json only after a successful send,
/// so a failure retries on the next tick and a day is never sent twice. Nothing is sent when nothing is due today.
/// </summary>
internal sealed class TodayPushSource : IDisposable
{
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);

    private readonly SourceEnv _env;
    private readonly HaClient _ha;
    private readonly ComingUpSource _comingUp;
    private readonly RemindersSource _reminders;
    private readonly System.Threading.Timer _timer;
    private int _busy;
    private bool _failing;

    public TodayPushSource(SourceEnv env, HaClient ha, ComingUpSource comingUp, RemindersSource reminders)
    {
        _env = env;
        _ha = ha;
        _comingUp = comingUp;
        _reminders = reminders;
        _timer = new System.Threading.Timer(_ => _ = OnTick(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Start() => _timer.Change(TimeSpan.FromSeconds(20), Tick);

    private async Task OnTick()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var now = _env.Time.GetUtcNow();
            var tz = _env.Tz;
            if (!TodayDigest.ShouldSend(now, tz, _env.Config().PushHour, PushStateStore.LastSent(_env.DataDir))) return;
            // Wait for the first Canvas and reminders fetches so a startup catch-up never sends a partial list.
            if (!_comingUp.FeedAttempted || !_reminders.Attempted) return;

            var lines = TodayDigest.Lines(_comingUp.AllItems(now, _reminders.Items), now, tz);
            if (lines is null) return; // nothing due today; checked again next tick in case something is added

            var r = await _ha.Call(TodayDigest.Command(TodayDigest.Title, string.Join("\n", lines)));
            if (r.Ok)
            {
                PushStateStore.Save(_env.DataDir, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, tz).DateTime));
                Log.Info($"today push sent ({lines.Count} items)");
                _failing = false;
            }
            else if (!_failing)
            {
                Log.Info($"today push failed ({r.Problem}), retrying every minute");
                _failing = true;
            }
        }
        catch (Exception ex)
        {
            Log.Info($"today push error ({Poller<int>.Describe(ex)})");
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    public void Dispose() => _timer.Dispose();
}
