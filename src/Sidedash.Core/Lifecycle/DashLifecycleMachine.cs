namespace Sidedash.Core.Lifecycle;

/// <summary>
/// Explicit state machine modeling SideDash's WorkerW/Explorer × CoreWebView2 × Bridge × InputForwarder
/// lifecycle invariants. Used both as the specification enforced by TrayHost/DashWindow/Bridge/InputForwarder
/// and as the executable oracle for adversarial transition testing.
/// </summary>
public enum DashPhase
{
    Idle,
    InitializingWebView,
    ReadyWorkerW,
    ReadyFallback,
    DeferredRebuild,
    Exiting,
}

public sealed class DashLifecycleMachine
{
    private static readonly TimeSpan RebuildCooldown = TimeSpan.FromMinutes(1);

    private readonly HashSet<string> _cachedCards = new(StringComparer.Ordinal);
    private readonly List<string> _sentTransient = [];
    private int _dashGen;
    private int _activeBridgeGen;
    private int _deferredForGen;
    private bool _hasDash;
    private bool _recreateTimerArmed;
    private bool _inputHooked;
    private int _pressedButtons;
    private bool _pointerInside;
    private int _targetHwnd;
    private DateTimeOffset _lastRebuild = DateTimeOffset.MinValue;

    public DashPhase Phase { get; private set; } = DashPhase.Idle;
    public int ActiveDashGen => _hasDash ? _dashGen : 0;
    public int AttachedBridgeGen => _activeBridgeGen;
    public bool InputHooked => _inputHooked;
    public int PressedButtons => _pressedButtons;
    public bool PointerInside => _pointerInside;
    public int TargetHwnd => _targetHwnd;
    public bool RecreateTimerArmed => _recreateTimerArmed;
    public IReadOnlySet<string> CachedCards => _cachedCards;
    public IReadOnlyList<string> SentTransient => _sentTransient;
    public int LiveDashCount { get; private set; }

    /// <summary>Asserts every lifecycle invariant holds after every transition.</summary>
    public void AssertInvariants()
    {
        if (LiveDashCount < 0 || LiveDashCount > 1)
            throw new InvalidOperationException($"Invariant violation: LiveDashCount={LiveDashCount} (must be 0 or 1)");

        if (_activeBridgeGen != 0 && (!_hasDash || _activeBridgeGen != _dashGen))
            throw new InvalidOperationException($"Invariant violation: Bridge attached to stale gen {_activeBridgeGen} (active={ActiveDashGen})");

        if ((Phase is DashPhase.DeferredRebuild or DashPhase.Idle or DashPhase.Exiting) && (_inputHooked || _activeBridgeGen != 0))
            throw new InvalidOperationException($"Invariant violation: Phase={Phase} must have InputHooked=false and Bridge detached");

        if (!_inputHooked && (_pressedButtons != 0 || _pointerInside || _targetHwnd != 0))
            throw new InvalidOperationException($"Invariant violation: Unhooked input still has buttons={_pressedButtons}, inside={_pointerInside}, target={_targetHwnd}");

        if (_cachedCards.Contains("deckToast") || _cachedCards.Contains("deckResult") || _cachedCards.Contains("wheel") || _cachedCards.Contains("spectrum"))
            throw new InvalidOperationException("Invariant violation: transient message leaked into Bridge._last replay cache");
    }

    public int CreateDash(bool progmanReady)
    {
        if (Phase == DashPhase.Exiting) return 0;
        if (_hasDash) return _dashGen; // guard against double-create race

        _recreateTimerArmed = false;
        if (!progmanReady)
        {
            _recreateTimerArmed = true;
            Phase = DashPhase.Idle;
            AssertInvariants();
            return 0;
        }

        _dashGen++;
        _hasDash = true;
        LiveDashCount = 1;
        _deferredForGen = 0;
        Phase = DashPhase.InitializingWebView;
        AssertInvariants();
        return _dashGen;
    }

    /// <summary>Async WebView2 CoreReady callback arrives for <paramref name="gen"/>.</summary>
    public bool OnCoreReady(int gen, bool workerWAttached)
    {
        if (Phase == DashPhase.Exiting || !_hasDash || gen != _dashGen || Phase == DashPhase.DeferredRebuild)
        {
            AssertInvariants();
            return false; // stale/disposed core MUST NOT attach
        }

        _activeBridgeGen = gen;
        Phase = workerWAttached ? DashPhase.ReadyWorkerW : DashPhase.ReadyFallback;
        if (workerWAttached)
        {
            _inputHooked = true;
            _targetHwnd = gen * 100 + 1;
        }
        else
        {
            UnhookInput();
        }
        AssertInvariants();
        return true;
    }

    public bool OnPointerDown(int buttonMask)
    {
        if (!_inputHooked) return false;
        _pointerInside = true;
        _pressedButtons |= buttonMask;
        AssertInvariants();
        return true;
    }

    public bool OnPointerUp(int buttonMask)
    {
        if (!_inputHooked || (_pressedButtons & buttonMask) == 0) return false;
        _pressedButtons &= ~buttonMask;
        AssertInvariants();
        return true;
    }

    /// <summary>Wheel events are suppressed while a pointer button is held so a click cannot race a page flip.</summary>
    public bool ShouldForwardWheel() => _inputHooked && _pressedButtons == 0 && _activeBridgeGen == _dashGen;

    public bool OnWebMessage(int senderCoreGen, string cmd)
    {
        if (senderCoreGen != _activeBridgeGen || _activeBridgeGen == 0)
        {
            AssertInvariants();
            return false; // detached/stale core ignored
        }
        if (cmd == "page.ready")
        {
            // Replay only cached cards (never transient deckResult/deckToast)
        }
        AssertInvariants();
        return true;
    }

    public void PostCard(string card, bool transient)
    {
        if (transient) _sentTransient.Add(card);
        else _cachedCards.Add(card);
        AssertInvariants();
    }

    /// <summary>WorkerW/Explorer destroyed our dash window handle.</summary>
    public void OnDashHandleDestroyed(int gen)
    {
        if (Phase == DashPhase.Exiting || !_hasDash || gen != _dashGen) return;
        UnhookInput();
        _activeBridgeGen = 0;
        _hasDash = false;
        LiveDashCount = 0;
        _deferredForGen = 0;
        Phase = DashPhase.Idle;
        _recreateTimerArmed = true;
        AssertInvariants();
    }

    /// <summary>Queued UI callback from OnDashHandleDestroyed.</summary>
    public void OnQueuedRecreateArm()
    {
        if (Phase == DashPhase.Exiting || _hasDash) return;
        _recreateTimerArmed = true;
        AssertInvariants();
    }

    /// <summary>Explorer TaskbarCreated broadcast.</summary>
    public void OnShellRestarted(bool progmanReady)
    {
        if (Phase == DashPhase.Exiting) return;
        if (!_hasDash)
        {
            _recreateTimerArmed = false;
            CreateDash(progmanReady);
        }
        else if (Phase == DashPhase.DeferredRebuild)
        {
            // Explorer restarted while a dead browser waited on cooldown -> rebuild cleanly now
            DisposeCurrentDash();
            CreateDash(progmanReady);
        }
        else
        {
            // Relocate existing dash
            if (Phase == DashPhase.ReadyWorkerW)
            {
                UnhookInput();
                _inputHooked = true;
                _targetHwnd = _dashGen * 100 + 2;
            }
        }
        AssertInvariants();
    }

    /// <summary>WebView2 browser process exited unexpectedly.</summary>
    public void OnBrowserFailed(int gen, DateTimeOffset now, bool progmanReady)
    {
        if (Phase == DashPhase.Exiting || !_hasDash || gen != _dashGen) return;

        // ALWAYS suspend input & detach bridge immediately on dead browser (even if rebuild is deferred!)
        UnhookInput();
        _activeBridgeGen = 0;

        var wait = _lastRebuild + RebuildCooldown - now;
        if (wait > TimeSpan.Zero)
        {
            _deferredForGen = gen;
            Phase = DashPhase.DeferredRebuild;
            AssertInvariants();
            return;
        }

        _lastRebuild = now;
        DisposeCurrentDash();
        CreateDash(progmanReady);
        AssertInvariants();
    }

    public void OnDeferredRebuildDue(int forGen, DateTimeOffset now, bool progmanReady)
    {
        if (Phase == DashPhase.Exiting || !_hasDash || forGen != _dashGen || _deferredForGen != forGen) return;
        _deferredForGen = 0;
        OnBrowserFailed(forGen, now, progmanReady);
    }

    public void OnRecreateTimerTick(bool progmanReady)
    {
        if (!_recreateTimerArmed) return;
        _recreateTimerArmed = false;
        CreateDash(progmanReady);
    }

    public void Exit()
    {
        Phase = DashPhase.Exiting;
        _recreateTimerArmed = false;
        DisposeCurrentDash();
        AssertInvariants();
    }

    private void DisposeCurrentDash()
    {
        UnhookInput();
        _activeBridgeGen = 0;
        _deferredForGen = 0;
        _hasDash = false;
        LiveDashCount = 0;
        if (Phase != DashPhase.Exiting) Phase = DashPhase.Idle;
    }

    private void UnhookInput()
    {
        _inputHooked = false;
        _pressedButtons = 0;
        _pointerInside = false;
        _targetHwnd = 0;
    }
}
