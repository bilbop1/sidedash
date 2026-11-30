using Sidedash.Core.Common;

namespace Sidedash.Core.Tests.Common;

public class RelativeTimeTests
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 21, 41, 0, TimeSpan.FromHours(-6));

    [Fact]
    public void AgoSameDayIsToday() =>
        Assert.Equal("today", RelativeTime.Ago(Now, Now.AddHours(-5), Tz));

    [Fact]
    public void AgoUnderSevenDaysIsDays()
    {
        Assert.Equal("1d", RelativeTime.Ago(Now, Now.AddDays(-1), Tz));
        Assert.Equal("6d", RelativeTime.Ago(Now, Now.AddDays(-6), Tz));
    }

    [Fact]
    public void AgoWeeks()
    {
        Assert.Equal("1 wk", RelativeTime.Ago(Now, Now.AddDays(-8), Tz));
        Assert.Equal("4 wk", RelativeTime.Ago(Now, Now.AddDays(-34), Tz));
    }

    [Fact]
    public void AgoMonths()
    {
        Assert.Equal("1 mo", RelativeTime.Ago(Now, Now.AddDays(-35), Tz));
        Assert.Equal("2 mo", RelativeTime.Ago(Now, Now.AddDays(-70), Tz));
    }

    [Fact]
    public void AgoYears()
    {
        Assert.Equal("1 yr", RelativeTime.Ago(Now, Now.AddDays(-365), Tz));
        Assert.Equal("2 yr", RelativeTime.Ago(Now, Now.AddDays(-800), Tz));
    }

    [Fact]
    public void ShortScales()
    {
        Assert.Equal("just now", RelativeTime.Short(Now, Now.AddSeconds(-59)));
        Assert.Equal("1m", RelativeTime.Short(Now, Now.AddMinutes(-1)));
        Assert.Equal("59m", RelativeTime.Short(Now, Now.AddMinutes(-59)));
        Assert.Equal("1h", RelativeTime.Short(Now, Now.AddMinutes(-60)));
        Assert.Equal("2h", RelativeTime.Short(Now, Now.AddHours(-2)));
        Assert.Equal("2h", RelativeTime.Short(Now, Now.AddHours(-2).AddMinutes(-59)));
        Assert.Equal("1d", RelativeTime.Short(Now, Now.AddHours(-24)));
        Assert.Equal("3d", RelativeTime.Short(Now, Now.AddDays(-3)));
    }

    [Fact]
    public void ShortFutureIsJustNow() =>
        Assert.Equal("just now", RelativeTime.Short(Now, Now.AddMinutes(5)));
}
