using Sidedash.Core.Shortcuts;

namespace Sidedash.Core.Tests.Shortcuts;

public class HotkeyTests
{
    [Fact]
    public void Hotkey_Parse_EmergencyRestore()
    {
        Assert.True(Hotkey.TryParse("Ctrl+Alt+Shift+F11", out var k));
        Assert.Equal(new Hotkey(true, true, true, false, 0x7A), k);
    }

    [Fact]
    public void Hotkey_Parse_Screenshot()
    {
        Assert.True(Hotkey.TryParse("Win+Shift+S", out var k));
        Assert.Equal(new Hotkey(false, false, true, true, 0x53), k);
    }

    [Fact]
    public void Hotkey_Parse_DigitAndCaseInsensitive()
    {
        Assert.True(Hotkey.TryParse("ctrl + ALT + 1", out var k));
        Assert.Equal(new Hotkey(true, true, false, false, 0x31), k);
        Assert.True(Hotkey.TryParse("Control+f24", out var f));
        Assert.Equal(0x87, f.VirtualKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("garbage")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+F0")]
    [InlineData("Ctrl++")]
    [InlineData("Ctrl+Enter")]
    public void Hotkey_Parse_Garbage_False(string text)
    {
        Assert.False(Hotkey.TryParse(text, out _));
    }
}

public class FocusTimerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void FocusTimer_EndsOnce()
    {
        var t = new FocusTimer();
        t.Toggle(T0, TimeSpan.FromMinutes(25));

        Assert.Equal(T0.AddMinutes(25), t.EndsAt);
        Assert.False(t.CheckEnded(T0.AddMinutes(24)));
        Assert.True(t.CheckEnded(T0.AddMinutes(25)));
        Assert.False(t.CheckEnded(T0.AddMinutes(26)));
        Assert.Null(t.EndsAt);
    }

    [Fact]
    public void FocusTimer_ToggleWhileRunning_Cancels()
    {
        var t = new FocusTimer();
        t.Toggle(T0, TimeSpan.FromMinutes(25));
        t.Toggle(T0.AddMinutes(5), TimeSpan.FromMinutes(25));

        Assert.Null(t.EndsAt);
        Assert.False(t.CheckEnded(T0.AddMinutes(30)));
    }

    [Fact]
    public void FocusTimer_Idle_CheckEndedFalse()
    {
        Assert.False(new FocusTimer().CheckEnded(T0));
    }
}
