using Sidedash.Core.Dates;
using Sidedash.Core.Lights;

namespace Sidedash.App.Sources;

/// <summary>
/// Polls Home Assistant <c>todo.reminders</c> every <c>remindersIntervalSec</c> (300 s by default) and hands the open items with
/// a due date to Coming up. A failed call keeps the last good items. Only state changes are logged, and never URLs or tokens.
/// </summary>
internal sealed class RemindersSource(SourceEnv env, HaClient ha, Action changed) : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private volatile IReadOnlyList<ComingUpItem> _items = [];
    private volatile bool _attempted;
    private bool _failing;
    private Task? _loop;

    /// <summary>The last good reminders (empty until the first success).</summary>
    public IReadOnlyList<ComingUpItem> Items => _items;

    /// <summary>True once the first fetch has finished, successfully or not.</summary>
    public bool Attempted => _attempted;

    public void Start() => _loop ??= Task.Run(() => Run(_cts.Token));

    private async Task Run(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Fetch();
                var every = TimeSpan.FromSeconds(Math.Max(env.Config().RemindersIntervalSec, 30));
                await Task.Delay(every, env.Time, ct);
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task Fetch()
    {
        string? problem;
        try
        {
            var (path, body) = HaReminders.Command;
            var r = await ha.Post(path, body);
            if (!r.Ok) problem = r.Problem;
            else if (HaReminders.Parse(r.Value ?? "", env.Tz) is { } items)
            {
                problem = null;
                var before = _items.Count;
                _items = items;
                if (!_attempted || _failing || before != items.Count) Log.Info($"reminders: {items.Count} with a due date");
                changed();
            }
            else problem = "unexpected response";
        }
        catch (Exception ex)
        {
            problem = Poller<int>.Describe(ex);
        }

        if (problem is not null && !_failing) Log.Info($"reminders fetch failed ({problem}), keeping last good");
        _failing = problem is not null;
        _attempted = true;
    }

    public void Dispose() => _cts.Cancel();
}
