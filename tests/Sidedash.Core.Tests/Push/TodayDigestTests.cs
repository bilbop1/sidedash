using Sidedash.Core.Dates;
using Sidedash.Core.Push;

namespace Sidedash.Core.Tests.Push;

public class TodayDigestTests
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly TimeSpan Cst = TimeSpan.FromHours(-6);
    private static readonly DateTimeOffset Morning = new(2026, 11, 26, 8, 0, 0, Cst);

    private static DateTimeOffset At(int day, int h, int m = 0) => new(2026, 11, day, h, m, 0, Cst);
    private static DateTimeOffset Midnight(int day) => new(2026, 11, day, 0, 0, 0, Cst);

    [Fact]
    public void Lines_ListEveryKindDueToday_InTimeOrder_WithShortLines_ExceptTimedReminders()
    {
        var items = new[]
        {
            new ComingUpItem(ItemKind.Holiday, "Thanksgiving", "Thu, Nov 26", Midnight(26), false),
            new ComingUpItem(ItemKind.Birthday, "Grammy’s birthday", "Thu, Nov 26", Midnight(26), false),
            new ComingUpItem(ItemKind.Test, "Exam 3", "Test · MRKT 3730 · 1:45 pm", At(26, 13, 45), true, "t"),
            new ComingUpItem(ItemKind.School, "Reading notes", "MGMT 4350 · 11:59 pm", At(26, 23, 59), true, "s"),
            new ComingUpItem(ItemKind.School, "Essay", "", At(26, 9), true, "s2"),
            new ComingUpItem(ItemKind.Reminder, "Withdraw cash", "5:00 pm", At(26, 17), true),
            new ComingUpItem(ItemKind.Reminder, "Renew tags", "Thu, Nov 26", Midnight(26), false),
            new ComingUpItem(ItemKind.School, "Tomorrow hw", "MGMT 4350 · 11:59 pm", At(27, 23, 59), true, "x"),
            new ComingUpItem(ItemKind.Birthday, "Yesterday", "", Midnight(25), false),
        };

        var lines = TodayDigest.Lines(items, Morning, Tz);

        Assert.Equal(
        [
            "⏰ Renew tags",
            "🎂 Grammy’s birthday",
            "🎉 Thanksgiving",
            "📚 Essay",
            "📝 Test: Exam 3 (MRKT 3730, 1:45 pm)",
            "📚 Reading notes (MGMT 4350, 11:59 pm)",
        ], lines);
    }

    [Fact]
    public void Lines_NothingToday_IsNull()
    {
        var items = new[] { new ComingUpItem(ItemKind.Holiday, "Later", "", Midnight(27), false) };
        Assert.Null(TodayDigest.Lines(items, Morning, Tz));
        Assert.Null(TodayDigest.Lines([], Morning, Tz));
    }

    [Fact]
    public void Lines_UseLocalDay_NotUtc()
    {
        // 11 pm Chicago on the 26th is the 27th in UTC: still today.
        var late = new ComingUpItem(ItemKind.School, "Late", "MGMT 4350 · 11:00 pm", new DateTimeOffset(2026, 11, 27, 5, 0, 0, TimeSpan.Zero), true, "l");
        Assert.Equal(["📚 Late (MGMT 4350, 11:00 pm)"], TodayDigest.Lines([late], Morning, Tz));
    }

    [Fact]
    public void Lines_ExcludeTimedReminders_HaPushesThoseAtTheirDueTime()
    {
        var items = new[]
        {
            new ComingUpItem(ItemKind.Reminder, "Withdraw cash", "5:00 pm", At(26, 17), true),
            new ComingUpItem(ItemKind.School, "Essay", "MGMT 4350 · 9:00 am", At(26, 9), true, "s"),
        };
        Assert.Equal(["📚 Essay (MGMT 4350, 9:00 am)"], TodayDigest.Lines(items, Morning, Tz));
    }

    [Fact]
    public void Lines_KeepAllDayReminders()
    {
        var items = new[]
        {
            new ComingUpItem(ItemKind.Reminder, "Renew tags", "Thu, Nov 26", Midnight(26), false),
            new ComingUpItem(ItemKind.Reminder, "Withdraw cash", "5:00 pm", At(26, 17), true),
        };
        Assert.Equal(["⏰ Renew tags"], TodayDigest.Lines(items, Morning, Tz));
    }

    [Fact]
    public void Lines_OnlyTimedRemindersToday_IsNull()
    {
        var items = new[]
        {
            new ComingUpItem(ItemKind.Reminder, "Withdraw cash", "5:00 pm", At(26, 17), true),
            new ComingUpItem(ItemKind.Reminder, "Call bank", "10:00 am", At(26, 10), true),
        };
        Assert.Null(TodayDigest.Lines(items, Morning, Tz));
    }

    [Theory]
    [InlineData(7, 59, null, false)]          // before the push hour
    [InlineData(8, 0, null, true)]            // on time, never sent
    [InlineData(8, 0, "2026-11-25", true)]    // sent yesterday
    [InlineData(8, 0, "2026-11-26", false)]   // already sent today: never twice
    [InlineData(15, 30, null, true)]          // catch-up: PC was off at 8
    [InlineData(23, 59, "2026-11-20", true)]  // catch-up right before midnight
    [InlineData(23, 59, "2026-11-26", false)]
    public void ShouldSend(int hour, int minute, string? lastSent, bool expected)
    {
        DateOnly? last = lastSent is null ? null : DateOnly.Parse(lastSent);
        Assert.Equal(expected, TodayDigest.ShouldSend(At(26, hour, minute), Tz, pushHour: 8, last));
    }

    [Fact]
    public void ShouldSend_NextDayAfterSending_IsTrueAgainAtPushHour()
    {
        var sent = new DateOnly(2026, 11, 26);
        Assert.False(TodayDigest.ShouldSend(At(27, 7, 0), Tz, 8, sent));
        Assert.True(TodayDigest.ShouldSend(At(27, 8, 0), Tz, 8, sent));
    }

    [Fact]
    public void ShouldSend_UsesLocalTime()
    {
        // 14:00 UTC is 8:00 Chicago (CST).
        Assert.True(TodayDigest.ShouldSend(new DateTimeOffset(2026, 11, 26, 14, 0, 0, TimeSpan.Zero), Tz, 8, null));
        Assert.False(TodayDigest.ShouldSend(new DateTimeOffset(2026, 11, 26, 13, 59, 0, TimeSpan.Zero), Tz, 8, null));
    }

    [Fact]
    public void Command_PostsToPhonePushScript_WithEscapedJson_TitleAndMessageOnly()
    {
        var (path, body) = TodayDigest.Command("Today", "🎂 Sam’s birthday\n⏰ \"Quote\" (5:00 pm)");

        Assert.Equal("/api/services/script/phone_push", path);
        using var doc = System.Text.Json.JsonDocument.Parse(body);
        Assert.Equal("Today", doc.RootElement.GetProperty("title").GetString());
        Assert.Equal("🎂 Sam’s birthday\n⏰ \"Quote\" (5:00 pm)", doc.RootElement.GetProperty("message").GetString());
        Assert.False(doc.RootElement.TryGetProperty("tags", out _));
        Assert.Equal(2, doc.RootElement.EnumerateObject().Count());
    }
}
