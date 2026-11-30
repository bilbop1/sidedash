using Sidedash.Core.Common;

namespace Sidedash.Core.Tests.Common;

public class SourceStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 21, 41, 0, TimeSpan.FromHours(-6));
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    [Fact]
    public void StartsEmptyAndStale()
    {
        var s = new SourceState<string>();
        Assert.Null(s.LastGood);
        Assert.Null(s.LastSuccess);
        Assert.Equal(0, s.Failures);
        Assert.True(s.IsStale(Now, Interval));
        Assert.Equal(Interval, s.NextDelay(Interval));
    }

    [Fact]
    public void SucceedStoresValueAndResetsFailures()
    {
        var s = new SourceState<string>();
        s.Fail();
        s.Succeed("ok", Now);
        Assert.Equal("ok", s.LastGood);
        Assert.Equal(Now, s.LastSuccess);
        Assert.Equal(0, s.Failures);
        Assert.Equal(Interval, s.NextDelay(Interval));
    }

    [Fact]
    public void FailKeepsLastGood()
    {
        var s = new SourceState<string>();
        s.Succeed("ok", Now);
        s.Fail();
        Assert.Equal("ok", s.LastGood);
        Assert.Equal(1, s.Failures);
    }

    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(3, 120)]
    [InlineData(4, 240)]
    [InlineData(5, 480)]
    [InlineData(6, 900)]
    [InlineData(7, 900)]
    [InlineData(100, 900)]
    public void BackoffDoublesFromThirtySecondsCappedAtInterval(int failures, int expectedSeconds)
    {
        var s = new SourceState<int>();
        for (var i = 0; i < failures; i++) s.Fail();
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), s.NextDelay(Interval));
    }

    [Fact]
    public void BackoffNeverExceedsShortInterval()
    {
        var s = new SourceState<int>();
        s.Fail();
        Assert.Equal(TimeSpan.FromSeconds(10), s.NextDelay(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void StaleOnlyAfterTwoIntervals()
    {
        var s = new SourceState<string>();
        s.Succeed("ok", Now);
        Assert.False(s.IsStale(Now.AddMinutes(30), Interval));
        Assert.True(s.IsStale(Now.AddMinutes(31), Interval));
    }
}
