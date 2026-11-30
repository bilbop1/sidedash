using System.Drawing;
using Sidedash.Core.Common;

namespace Sidedash.Core.Tests.Common;

public class InputHoldOffTests
{
    private static readonly Rectangle Main = new(0, 0, 2560, 1440);
    private const int Normal = 5, Busy = 2, D3D = 3, Presenting = 4;

    [Fact]
    public void NormalState_NeverHoldsOff() =>
        Assert.Null(InputHoldOff.Reason(Normal, Main, Main));

    [Fact]
    public void D3DFullScreen_AndPresentation_AlwaysHoldOff()
    {
        Assert.NotNull(InputHoldOff.Reason(D3D, null, Rectangle.Empty));
        Assert.NotNull(InputHoldOff.Reason(Presenting, null, Rectangle.Empty));
    }

    [Fact]
    public void Busy_FromAnOverlay_WhileTheForegroundIsAWindow_DoesNotHoldOff()
    {
        // Sunglasses (Sunshade) keeps a click-through topmost overlay on every monitor, which Windows reports as
        // QUNS_BUSY; the foreground app (here Spotify) is an ordinary window.
        Assert.Null(InputHoldOff.Reason(Busy, new Rectangle(-1566, 299, 1548, 941), new Rectangle(-1920, 172, 1920, 1080)));
    }

    [Fact]
    public void Busy_WithNoForegroundWindow_DoesNotHoldOff() =>
        Assert.Null(InputHoldOff.Reason(Busy, null, Rectangle.Empty));

    [Fact]
    public void Busy_WithAFullScreenForegroundWindow_HoldsOff()
    {
        Assert.NotNull(InputHoldOff.Reason(Busy, Main, Main));
        // Borderless windows often overhang their monitor by a few pixels.
        Assert.NotNull(InputHoldOff.Reason(Busy, Rectangle.FromLTRB(-8, -8, 2568, 1448), Main));
    }
}
