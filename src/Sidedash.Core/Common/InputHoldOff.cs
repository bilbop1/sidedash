using System.Drawing;

namespace Sidedash.Core.Common;

/// <summary>
/// Decides whether the dash's mouse hook must stay off (a full-screen game, video or presentation is running).
/// <para>
/// Windows reports QUNS_BUSY for any topmost window that covers a monitor, including click-through overlays such
/// as the Sunglasses/Sunshade dimmer, which never takes focus. So BUSY only counts when the foreground window
/// itself fills its monitor. D3D full-screen and presentation mode always count.
/// </para>
/// </summary>
public static class InputHoldOff
{
    private const int QunsBusy = 2, QunsD3DFullScreen = 3, QunsPresentation = 4;

    /// <summary>
    /// Null when the hook may run, otherwise the reason it is held off. <paramref name="foreground"/> is the
    /// foreground window's rectangle (null when there is none or it is the desktop), <paramref name="monitor"/>
    /// the bounds of the monitor it is on.
    /// </summary>
    public static string? Reason(int notificationState, Rectangle? foreground, Rectangle monitor) => notificationState switch
    {
        QunsD3DFullScreen => "full-screen Direct3D app",
        QunsPresentation => "presentation mode",
        QunsBusy when foreground is { } fg && !monitor.IsEmpty && Covers(fg, monitor) => "full-screen app",
        _ => null,
    };

    private static bool Covers(Rectangle window, Rectangle monitor) =>
        window.Left <= monitor.Left && window.Top <= monitor.Top &&
        window.Right >= monitor.Right && window.Bottom >= monitor.Bottom;
}
