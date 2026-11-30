using Sidedash.Core.Common;

namespace Sidedash.App.Sources;

/// <summary>
/// Fetches on an interval, keeps the last good value in a <see cref="SourceState{T}"/> and posts a card after every
/// attempt. Failures keep the data (the card goes stale after 2x the interval) and retry with backoff. The card is
/// re-posted every minute so "updated 2h ago" text ages. Exceptions are logged by type only: messages can carry URLs.
/// </summary>
internal sealed class Poller<T> : IDisposable
{
    internal static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RepostEvery = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(45);

    private readonly string _card;
    private readonly TimeSpan _interval;
    private readonly Func<CancellationToken, Task<T>> _fetch;
    private readonly Bridge _bridge;
    private readonly TimeProvider _time;
    private readonly Func<T, DateTimeOffset, object?>? _project;
    private readonly SourceState<T> _state = new();
    private readonly SemaphoreSlim _kick = new(0, 1);
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    public Poller(string card, TimeSpan interval, Func<CancellationToken, Task<T>> fetch, Bridge bridge, TimeProvider time,
        Func<T, DateTimeOffset, object?>? project = null)
    {
        _project = project;
        _card = card;
        _interval = interval < MinInterval ? MinInterval : interval; // never hammer a service, whatever the config says
        _fetch = fetch;
        _bridge = bridge;
        _time = time;
    }

    public void Start() => _loop ??= Task.Run(() => Run(_cts.Token));

    /// <summary>Fetch again as soon as the current wait (or attempt) ends.</summary>
    public void Kick()
    {
        try { _kick.Release(); }
        catch (SemaphoreFullException) { }
        catch (ObjectDisposedException) { }
    }

    /// <summary>Kick after a delay (e.g. read the state back once a command has had time to land).</summary>
    public void KickAfter(TimeSpan delay) =>
        _ = Task.Delay(delay, _time, _cts.Token).ContinueWith(_ => Kick(), TaskContinuationOptions.OnlyOnRanToCompletion);

    private async Task Run(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Attempt(ct);

                var deadline = _time.GetUtcNow() + _state.NextDelay(_interval);
                while (!ct.IsCancellationRequested)
                {
                    var remaining = deadline - _time.GetUtcNow();
                    if (remaining <= TimeSpan.Zero) break;
                    if (await _kick.WaitAsync(remaining < RepostEvery ? remaining : RepostEvery, ct)) break;
                    if (_time.GetUtcNow() < deadline) Post(); // just ageing the staleness text
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task Attempt(CancellationToken ct)
    {
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
            linked.CancelAfter(AttemptTimeout);
            var value = await _fetch(linked.Token);
            _state.Succeed(value, _time.GetUtcNow());
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _state.Fail();
            Log.Info($"{_card}: fetch failed ({Describe(ex)}), failure #{_state.Failures}");
        }
        Post();
    }

    /// <summary>
    /// Posts the card. With a projection, the payload is rebuilt from the last good value against the clock on every post,
    /// so day-relative text (earnings "today", Coming up countdowns) keeps up with midnight even while fetches fail.
    /// </summary>
    private void Post()
    {
        var now = _time.GetUtcNow();
        var msg = CardMessage.From(_card, _state, now, _interval);
        if (_project is not null && _state.LastSuccess is not null && _state.LastGood is { } good)
        {
            try { msg = msg with { Data = _project(good, now) }; }
            catch (Exception ex) { Log.Info($"{_card}: projection failed ({Describe(ex)})"); }
        }
        _bridge.Post(msg);
    }

    /// <summary>Exception type plus HTTP status. Never the message: it may hold a URL with a token in it.</summary>
    internal static string Describe(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: { } code } => $"HttpRequestException {(int)code}",
        OperationCanceledException => "timeout",
        _ => ex.GetType().Name,
    };

    public void Dispose()
    {
        _cts.Cancel();

    }
}
