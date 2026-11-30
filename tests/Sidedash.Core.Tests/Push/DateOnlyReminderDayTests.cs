using Sidedash.Core.Dates;
using Sidedash.Core.Push;

namespace Sidedash.Core.Tests.Push;

/// <summary>
/// A date-only Home Assistant due ("2026-11-20") is that calendar day in Chicago, end to end: parsed at local midnight,
/// not today on the evening before (after 6 PM Central, when UTC has already rolled over), today at 8 AM on the day,
/// and counted down as "1d" the evening before.
/// </summary>
public class DateOnlyReminderDayTests
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly TimeSpan Cst = TimeSpan.FromHours(-6);

    private static readonly DateTimeOffset ThuEvening = new(2026, 11, 19, 18, 58, 0, Cst); // 00:58 UTC Nov 20
    private static readonly DateTimeOffset FriMorning = new(2026, 11, 20, 8, 0, 0, Cst);

    private static IReadOnlyList<ComingUpItem> Reminders() => HaReminders.Parse(
        "{\"changed_states\":[],\"service_response\":{\"todo.reminders\":{\"items\":[" +
        "{\"summary\":\"Movie quote requirements assignment (due 5 PM)\",\"uid\":\"a\",\"status\":\"needs_action\",\"due\":\"2026-11-20\"}," +
        "{\"summary\":\"Skin sale cash unlocked\",\"uid\":\"b\",\"status\":\"needs_action\",\"due\":\"2026-11-25T18:00:00+00:00\"}," +
        "{\"summary\":\"Butterfly Knife is tradable\",\"uid\":\"c\",\"status\":\"needs_action\",\"due\":\"2026-11-23T13:00:00+00:00\"}" +
        "]}}}", Tz)!;

    [Fact]
    public void DateOnlyDue_IsLocalMidnightOfThatDate()
    {
        var i = Reminders().Single(r => r.Title.StartsWith("Movie", StringComparison.Ordinal));
        Assert.False(i.HasTime);
        Assert.Equal(new DateTimeOffset(2026, 11, 20, 0, 0, 0, Cst), i.When);
        Assert.Equal("Fri, Nov 20", i.Meta);
    }

    [Fact]
    public void DateOnlyDue_IsNotInTheDigest_OnTheEveningBefore()
    {
        Assert.Null(TodayDigest.Lines(Reminders(), ThuEvening, Tz));
    }

    [Fact]
    public void DateOnlyDue_IsTheOnlyLine_InThatDaysDigest()
    {
        var lines = TodayDigest.Lines(Reminders(), FriMorning, Tz);
        Assert.Equal(["⏰ Movie quote requirements assignment (due 5 PM)"], lines);
    }

    [Fact]
    public void DateOnlyDue_CountsDownOneDay_OnTheEveningBefore()
    {
        var row = ComingUp.Compose(Reminders(), ThuEvening, Tz)
            .Single(r => r.Title.StartsWith("Movie", StringComparison.Ordinal));
        Assert.Equal("1d", row.Countdown);
        Assert.True(row.Soon);
        Assert.Equal("Fri, Nov 20", row.Meta);
    }

    [Fact]
    public void DateOnlyDue_IsToday_OnThatMorning()
    {
        var row = ComingUp.Compose(Reminders(), FriMorning, Tz)
            .Single(r => r.Title.StartsWith("Movie", StringComparison.Ordinal));
        Assert.Equal("today", row.Countdown);
    }
}
