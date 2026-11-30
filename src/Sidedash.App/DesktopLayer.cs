namespace Sidedash.App;

/// <summary>
/// Puts a window on the desktop layer: behind desktop icons and every normal window, and untouched by Win+D.
/// </summary>
internal static class DesktopLayer
{
    // Undocumented Progman message that makes Explorer create the WorkerW used for wallpaper animation.
    private const uint WM_SPAWN_WORKER = 0x052C;

    /// <summary>
    /// Parents <paramref name="hwnd"/> to the WorkerW behind the desktop icons. Handles both layouts:
    /// Windows 11 24H2+ (WorkerW is a child of Progman, below SHELLDLL_DefView) and older builds
    /// (WorkerW is the top-level sibling right after the window that hosts SHELLDLL_DefView).
    /// Returns false when no WorkerW is found; the caller then pins the window to HWND_BOTTOM.
    /// </summary>
    public static bool Attach(IntPtr hwnd)
    {
        var workerW = FindWorkerW(out var layout);
        if (workerW == IntPtr.Zero)
        {
            Log.Info("desktop layer: no WorkerW found");
            return false;
        }

        // Make it a real child so coordinates and clipping follow the WorkerW.
        var style = (long)Native.GetWindowLongPtr(hwnd, Native.GWL_STYLE);
        style = (style & ~(long)Native.WS_POPUP) | Native.WS_CHILD | Native.WS_CLIPSIBLINGS;
        Native.SetWindowLongPtr(hwnd, Native.GWL_STYLE, new IntPtr(style));

        Native.SetParent(hwnd, workerW);
        if (Native.GetParent(hwnd) != workerW)
        {
            Log.Info("desktop layer: SetParent to WorkerW failed");
            Detach(hwnd);
            return false;
        }

        Native.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
        Log.Info($"desktop layer: attached to WorkerW 0x{workerW:X} ({layout} layout)");
        return true;
    }

    /// <summary>Returns the window to a top-level popup (used when attaching fails half-way).</summary>
    public static void Detach(IntPtr hwnd)
    {
        Native.SetParent(hwnd, IntPtr.Zero);
        var style = (long)Native.GetWindowLongPtr(hwnd, Native.GWL_STYLE);
        style = (style & ~(long)Native.WS_CHILD) | Native.WS_POPUP;
        Native.SetWindowLongPtr(hwnd, Native.GWL_STYLE, new IntPtr(style));
        Native.SetWindowPos(hwnd, Native.HWND_BOTTOM, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
    }

    /// <summary>True when <paramref name="hwnd"/> is currently parented inside the desktop (Progman/WorkerW).</summary>
    public static bool IsAttached(IntPtr hwnd)
    {
        var parent = Native.GetParent(hwnd);
        return parent != IntPtr.Zero && Native.IsWindow(parent) && Native.ClassOf(parent) == "WorkerW";
    }

    private static IntPtr FindWorkerW(out string layout)
    {
        layout = "none";
        var progman = Native.FindWindow("Progman", null);
        if (progman == IntPtr.Zero) return IntPtr.Zero;

        // 0xD/0x1 is what newer Explorer builds expect; 0/0 is the classic form. Both are harmless.
        Native.SendMessageTimeout(progman, WM_SPAWN_WORKER, new IntPtr(0xD), new IntPtr(0x1), Native.SMTO_NORMAL, 1000, out _);
        Native.SendMessageTimeout(progman, WM_SPAWN_WORKER, IntPtr.Zero, IntPtr.Zero, Native.SMTO_NORMAL, 1000, out _);

        // Windows 11 24H2+: WorkerW lives inside Progman.
        var inner = Native.FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
        if (inner != IntPtr.Zero)
        {
            layout = "Progman child";
            return inner;
        }

        // Older layout: the top-level window that hosts SHELLDLL_DefView, then the WorkerW right after it.
        IntPtr found = IntPtr.Zero;
        Native.EnumWindows((top, _) =>
        {
            if (Native.FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero) return true;
            found = Native.FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
            return false;
        }, IntPtr.Zero);

        // Hidden leftover WorkerWs exist on every desktop; only a visible one paints behind the icons.
        if (found != IntPtr.Zero && !Native.IsWindowVisible(found)) found = IntPtr.Zero;

        if (found != IntPtr.Zero) layout = "top-level sibling";
        return found;
    }
}
