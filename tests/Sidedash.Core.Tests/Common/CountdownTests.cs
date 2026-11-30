using Sidedash.Core.Common;

namespace Sidedash.Core.Tests.Common;

public class CountdownTests
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 21, 41, 0, TimeSpan.FromHours(-6));

    [Fact]
    public void SameLocalDayIsToday() =>
        Assert.Equal("today", Countdown.Text(Now, Now.AddHours(2), Tz));

    [Fact]
    public void CountsCalendarDaysNotTwentyFourHourBlocks() =>
        Assert.Equal("1d", Countdown.Text(Now, new DateTimeOffset(2026, 11, 3, 0, 30, 0, TimeSpan.FromHours(-6)), Tz));

    [Fact]
    public void FarDate() =>
        Assert.Equal("11d", Countdown.Text(Now, new DateTimeOffset(2026, 11, 13, 9, 0, 0, TimeSpan.FromHours(-6)), Tz));

    [Fact]
    public void UsesTargetTimeZoneForLocalDay()
    {
        // 03:30 UTC on Nov 3 is 21:30 on Nov 2 in Chicago: still today.
        var when = new DateTimeOffset(2026, 11, 3, 3, 30, 0, TimeSpan.Zero);
        Assert.Equal("today", Countdown.Text(Now, when, Tz));
    }

    [Fact]
    public void IsSoonWhenOneDayOrLess()
    {
        Assert.True(Countdown.IsSoon(Now, Now.AddHours(2), Tz));
        Assert.True(Countdown.IsSoon(Now, Now.AddDays(1), Tz));
        Assert.False(Countdown.IsSoon(Now, Now.AddDays(3), Tz));
    }
}
