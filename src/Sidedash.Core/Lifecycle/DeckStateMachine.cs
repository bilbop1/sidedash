namespace Sidedash.Core.Lifecycle;

public enum DeckView
{
    Page1 = 0,
    Page2 = 1,
    Earnings = 2,
}

public sealed record TileState(bool On, string SubLabel);

public sealed record PendingAction(
    string TileId,
    long Nonce,
    TileState Previous,
    TileState Optimistic,
    long StartedAtMs);

public sealed record EarningsDegradation(
    bool SourceOnline,
    bool IsStale,
    int? AgeSec,
    string BadgeText);

/// <summary>
/// Pure deterministic state machine for SideDash's Stream Deck card:
/// - Horizontal wheel paging (Page 1 &lt;-&gt; Page 2 &lt;-&gt; Earnings) with idle-resetting accumulator,
///   inertia tail-swallow cooldown, and pointer-down/click-race lock.
/// - Optimistic UI tile toggles with monotonic action nonces, backend confirm/rollback, and timeout rollback.
/// - Earnings privacy auto-lock on view switch + graceful stale-age degradation when the upstream source is unreachable.
/// </summary>
public sealed class DeckStateMachine
{
    public const int WheelThreshold = 75;
    public const long WheelIdleResetMs = 140;
    public const long WheelCooldownMs = 260;
    public const long ClickWheelLockMs = 180;
    public const long PointerLeaseMs = 2_500;
    public const long OptimisticTimeoutMs = 12_000;
    public const int StaleThresholdSec = 1_800; // 30 minutes

    private readonly Dictionary<string, TileState> _confirmed = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PendingAction> _pending = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _errorUntilMs = new(StringComparer.Ordinal);

    private long _nextNonce;
    private double _wheelAcc;
    private long _wheelLastEventMs = long.MinValue / 2;
    private long _wheelCooldownUntilMs = long.MinValue / 2;
    private int _wheelLastDir;
    private double _wheelLastAbsDelta;
    private long _pointerDownUntilMs = long.MinValue / 2;
    private long _clickLockUntilMs = long.MinValue / 2;

    public DeckView View { get; private set; } = DeckView.Page1;
    public bool EarningsRevealed { get; private set; }
    public long EarningsAutoReturnAtMs { get; private set; }
    public string LastToast { get; private set; } = "";
    public bool LastToastIsError { get; private set; }

    public void SetConfirmedTile(string tileId, bool on, string subLabel)
    {
        _confirmed[tileId] = new TileState(on, subLabel);
    }

    public TileState GetEffectiveTile(string tileId, long nowMs)
    {
        ExpireTimeouts(nowMs);
        if (_pending.TryGetValue(tileId, out var p)) return p.Optimistic;
        return _confirmed.TryGetValue(tileId, out var c) ? c : new TileState(false, "");
    }

    public bool IsPending(string tileId, long nowMs)
    {
        ExpireTimeouts(nowMs);
        return _pending.ContainsKey(tileId);
    }

    public bool HasErrorFlash(string tileId, long nowMs) =>
        _errorUntilMs.TryGetValue(tileId, out var until) && nowMs < until;

    public void SetPointerDown(bool down, long nowMs)
    {
        if (down)
        {
            _pointerDownUntilMs = nowMs + PointerLeaseMs;
            _wheelAcc = 0;
            _clickLockUntilMs = Math.Max(_clickLockUntilMs, nowMs + ClickWheelLockMs);
        }
        else
        {
            _pointerDownUntilMs = long.MinValue / 2;
        }
    }

    public void SetView(DeckView target, long nowMs)
    {
        if (View == DeckView.Earnings && target != DeckView.Earnings)
        {
            EarningsRevealed = false;
            EarningsAutoReturnAtMs = 0;
        }
        View = target;
        if (target == DeckView.Earnings)
        {
            EarningsAutoReturnAtMs = nowMs + 20_000;
        }
        AssertInvariants();
    }

    public void RevealEarnings(long nowMs)
    {
        if (View != DeckView.Earnings) return;
        EarningsRevealed = true;
        EarningsAutoReturnAtMs = nowMs + 20_000;
        AssertInvariants();
    }

    public void TickAutoReturn(long nowMs)
    {
        if (View == DeckView.Earnings && !EarningsRevealed && EarningsAutoReturnAtMs > 0 && nowMs >= EarningsAutoReturnAtMs)
        {
            SetView(DeckView.Page1, nowMs);
        }
    }

    /// <summary>
    /// Handles a horizontal/vertical wheel delta over #elCard.
    /// Returns true iff the view stepped by 1 page (never skips 2 pages in one gesture, never fires during pointer-down/click lock).
    /// </summary>
    public bool OnWheel(double axisDelta, long nowMs)
    {
        if (axisDelta == 0 || !double.IsFinite(axisDelta)) return false;

        // Block wheel paging while pointer is pressed (self-expiring lease) or inside post-click grace window
        if (nowMs < _pointerDownUntilMs || nowMs < _clickLockUntilMs)
        {
            _wheelAcc = 0;
            return false;
        }

        var dir = axisDelta > 0 ? 1 : -1;
        var absDelta = Math.Abs(axisDelta);
        var gap = nowMs - _wheelLastEventMs;
        _wheelLastEventMs = nowMs;

        // Reset stale accumulation after idle pause or direction reversal
        if (gap > WheelIdleResetMs || (_wheelAcc > 0 && axisDelta < 0) || (_wheelAcc < 0 && axisDelta > 0))
        {
            _wheelAcc = 0;
        }

        // Inside cooldown window: swallow decaying inertia ticks in the same direction
        if (nowMs < _wheelCooldownUntilMs)
        {
            if (dir == _wheelLastDir && absDelta <= _wheelLastAbsDelta + 15)
            {
                // Extend tail-swallow slightly for smooth trackpad inertia decay
                _wheelLastAbsDelta = absDelta;
                _wheelCooldownUntilMs = Math.Max(_wheelCooldownUntilMs, nowMs + 95);
                return false;
            }
            if (dir == _wheelLastDir)
            {
                _wheelLastAbsDelta = absDelta;
                return false;
            }
            // Deliberate opposite-direction flick cancels cooldown once past 120ms
            if (_wheelCooldownUntilMs - nowMs > WheelCooldownMs - 120)
                return false;
        }

        _wheelAcc += axisDelta;
        _wheelLastAbsDelta = absDelta;

        if (Math.Abs(_wheelAcc) < WheelThreshold) return false;

        var cur = (int)View;
        var next = Math.Clamp(cur + dir, 0, 2);
        _wheelAcc = 0;
        _wheelLastDir = dir;
        _wheelCooldownUntilMs = nowMs + WheelCooldownMs;

        if (next == cur) return false;
        SetView((DeckView)next, nowMs);
        return true;
    }

    /// <summary>Starts an optimistic toggle on <paramref name="tileId"/> and returns its monotonic nonce.</summary>
    public long BeginOptimisticAction(string tileId, bool optimisticOn, string optimisticSub, long nowMs)
    {
        ExpireTimeouts(nowMs);
        _clickLockUntilMs = Math.Max(_clickLockUntilMs, nowMs + ClickWheelLockMs);
        _wheelAcc = 0;

        // Preserve original ground-truth snapshot if chaining over an in-flight optimistic action
        var prev = _pending.TryGetValue(tileId, out var existing)
            ? existing.Previous
            : (_confirmed.TryGetValue(tileId, out var c) ? c : new TileState(false, ""));

        var nonce = ++_nextNonce;
        _pending[tileId] = new PendingAction(tileId, nonce, prev, new TileState(optimisticOn, optimisticSub), nowMs);
        _errorUntilMs.Remove(tileId);
        AssertInvariants();
        return nonce;
    }

    /// <summary>Applies a backend deckResult for <paramref name="nonce"/>; ignores stale out-of-order replies.</summary>
    public bool ApplyActionResult(string tileId, long nonce, bool ok, string message, long nowMs)
    {
        if (_pending.TryGetValue(tileId, out var p))
        {
            if (nonce != 0 && nonce < p.Nonce)
            {
                // Stale out-of-order response from an earlier tap — MUST NOT clobber newer optimistic state
                return false;
            }
            _pending.Remove(tileId);
            if (ok)
            {
                _confirmed[tileId] = p.Optimistic;
            }
            else
            {
                // Clean rollback to pre-tap truth + error flash
                _confirmed[tileId] = p.Previous;
                _errorUntilMs[tileId] = nowMs + 1_400;
            }
        }
        else if (!ok)
        {
            _errorUntilMs[tileId] = nowMs + 1_400;
        }

        LastToast = message;
        LastToastIsError = !ok;
        AssertInvariants();
        return true;
    }

    /// <summary>Rolls back any optimistic actions whose backend never responded within OptimisticTimeoutMs.</summary>
    public int ExpireTimeouts(long nowMs)
    {
        List<PendingAction>? expired = null;
        foreach (var p in _pending.Values)
        {
            if (nowMs - p.StartedAtMs >= OptimisticTimeoutMs)
            {
                expired ??= [];
                expired.Add(p);
            }
        }
        if (expired is null) return 0;

        foreach (var p in expired)
        {
            _pending.Remove(p.TileId);
            _confirmed[p.TileId] = p.Previous;
            _errorUntilMs[p.TileId] = nowMs + 1_400;
            LastToast = $"{p.TileId} timed out (rolled back)";
            LastToastIsError = true;
        }
        AssertInvariants();
        return expired.Count;
    }

    public static EarningsDegradation EvaluateEarningsDegradation(bool sourceOnline, int? ageSec, string? lastError)
    {
        var stale = !sourceOnline || (ageSec is int a && a >= StaleThresholdSec);
        if (!stale) return new EarningsDegradation(true, false, ageSec, "");

        var ageText = ageSec is int s && s >= 0 ? FormatAge(s) : "unknown age";
        var why = !sourceOnline ? "source offline" : "stale cache";
        var badge = $"Cached {ageText} · {why}";
        if (!string.IsNullOrWhiteSpace(lastError) && !sourceOnline && lastError.Length <= 28)
            badge = $"Cached {ageText} · {why}";
        return new EarningsDegradation(sourceOnline, true, ageSec, badge);
    }

    public static string FormatAge(int ageSec)
    {
        if (ageSec < 60) return $"{ageSec}s ago";
        if (ageSec < 3600) return $"{ageSec / 60}m ago";
        if (ageSec < 86400) return $"{ageSec / 3600}h ago";
        return $"{ageSec / 86400}d ago";
    }

    public void AssertInvariants()
    {
        if (View != DeckView.Earnings && EarningsRevealed)
            throw new InvalidOperationException("Invariant violation: EarningsRevealed=true while View != Earnings");
    }
}
