namespace Sidedash.App;

/// <summary>
/// Safety net for the "never takes focus" rule: remembers the last foreground window that isn't
/// Sidedash, and hands the foreground back to it if a dash event pulled the foreground away.
/// (WS_EX_NOACTIVATE, MA_NOACTIVATE and the input forwarder already keep focus where it is; this is the backstop.)
/// <para>
/// On the desktop layer the dash is a child window, so when it activates, the foreground window Windows
/// reports is its root (Progman/WorkerW), never the dash. That root counts as "stolen" only if it became
/// foreground at or after the dash event and the app being restored was foreground before the event, so a
/// deliberate click on the desktop earlier is left alone.
/// </para>
/// </summary>
internal sealed class FocusGuard : IDisposable
{
    private readonly Func<IntPtr> _dash;
    private readonly Native.WinEventProc _proc; // kept alive for the native hook
    private readonly IntPtr _hook;
    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private IntPtr _last;
    private long _lastAt;
    private IntPtr _rootFg;
    private long _rootFgAt = long.MinValue;

    public FocusGuard(Func<IntPtr> dashHandle)
    {
        _dash = dashHandle;
        _last = Native.GetForegroundWindow();
        _lastAt = Environment.TickCount64;
        _proc = OnForeground;
        _hook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero, _proc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
        if (_hook == IntPtr.Zero) Log.Error("focus guard: SetWinEventHook failed");
    }

    /// <summary>
    /// Call after a dash event (forwarded click, WebView2 focus, page command) that happened at
    /// <paramref name="eventTick"/> (<see cref="Environment.TickCount64"/>). Gives the foreground back if that
    /// event took it.
    /// </summary>
    public void RestoreIfStolen(long eventTick)
    {
        var dash = _dash();
        if (dash == IntPtr.Zero) return;
        var fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero) return;

        var root = Native.GetAncestor(dash, Native.GA_ROOT);
        var attached = root != IntPtr.Zero && root != dash;
        var stolen = IsDash(dash, fg) ||
                     (attached && fg == root && fg == _rootFg && _rootFgAt >= eventTick && _lastAt < eventTick);
        if (!stolen || _last == IntPtr.Zero || !Native.IsWindow(_last)) return;

        var ok = HandBack(_last);
        Log.Info($"focus guard: a dash event took the foreground ({Native.ClassOf(fg)}), handed back to {Native.ClassOf(_last)} (ok={ok})");
    }

    /// <summary>For triggers without a precise time: treats the last second as the event window.</summary>
    public void RestoreIfStolen() => RestoreIfStolen(Environment.TickCount64 - 1000);

    private void OnForeground(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (hwnd == IntPtr.Zero) return;
        var dash = _dash();
        if (dash != IntPtr.Zero)
        {
            if (IsDash(dash, hwnd)) return;
            var root = Native.GetAncestor(dash, Native.GA_ROOT);
            if (root != dash && hwnd == root)
            {
                // The desktop that hosts the dash: maybe a deliberate desktop click, maybe a steal. Decided later.
                _rootFg = hwnd;
                _rootFgAt = Environment.TickCount64;
                return;
            }
        }

        Native.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == _ownPid) return; // our own dialogs may take focus; they are not "the app he was using"
        _last = hwnd;
        _lastAt = Environment.TickCount64;
    }

    /// <summary>
    /// A background process may not take the foreground (foreground lock), and plain SetForegroundWindow fails
    /// here. A zero-length mouse input (no movement, no buttons) makes this process the source of the last input
    /// event, which is what the lock checks; then SetForegroundWindow is allowed. Same trick PowerToys uses.
    /// </summary>
    private static bool HandBack(IntPtr target)
    {
        if (Native.SetForegroundWindow(target)) return true;
        var nudge = new[] { new Native.MOUSE_INPUT() };
        Native.SendInput(1, nudge, System.Runtime.InteropServices.Marshal.SizeOf<Native.MOUSE_INPUT>());
        return Native.SetForegroundWindow(target);
    }

    private static bool IsDash(IntPtr dash, IntPtr hwnd) => hwnd == dash || Native.IsChild(dash, hwnd);

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) Native.UnhookWinEvent(_hook);
    }
}
