using Sidedash.Core.Common;

namespace Sidedash.Core.Tests.Common;

public class MidnightTests
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    [Fact]
    public void Until_OrdinaryEvening_LandsFiveSecondsPastLocalMidnight()
    {
        var now = new DateTimeOffset(2026, 11, 2, 21, 41, 0, TimeSpan.FromHours(-6));
        Assert.Equal(TimeSpan.FromHours(2) + TimeSpan.FromMinutes(18) + TimeSpan.FromSeconds(65), Midnight.Until(now, Tz));
    }

    [Fact]
    public void Until_DstFallBackDay_StillLandsPastLocalMidnight()
    {
        // Sun 2026-11-01 is a 25 hour day in Chicago.
        var now = new DateTimeOffset(2026, 11, 1, 0, 30, 0, TimeSpan.FromHours(-5));
        var fire = now + Midnight.Until(now, Tz);
        var local = TimeZoneInfo.ConvertTime(fire, Tz);
        Assert.Equal(new DateTime(2026, 11, 2, 0, 0, 5), local.DateTime);
    }

    [Fact]
    public void Until_DstSpringForwardNight_StillLandsPastMidnight()
    {
        var now = new DateTimeOffset(2026, 3, 8, 12, 0, 0, TimeSpan.FromHours(-5));
        var fire = now + Midnight.Until(now, Tz);
        Assert.Equal(new DateTime(2026, 3, 9, 0, 0, 5), TimeZoneInfo.ConvertTime(fire, Tz).DateTime);
    }

    [Fact]
    public void Until_UsesTheConfiguredZone_NotUtcOrLocal()
    {
        // 23:59:58 in Chicago is already the next day in UTC; the wait is 7 s, not 17 hours.
        var now = new DateTimeOffset(2026, 11, 2, 23, 59, 58, TimeSpan.FromHours(-6));
        Assert.Equal(TimeSpan.FromSeconds(7), Midnight.Until(now, Tz));
    }
}
