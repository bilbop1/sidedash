using System.Text.Json.Nodes;
using Sidedash.Core.Earnings;

namespace Sidedash.Core.Tests.Earnings;

public class ElevenLabsMapperTests
{
    private static readonly DateOnly Day = new(2026, 11, 2);

    private static string Fixture() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "elevenlabs-dashboard.json"));

    [Fact]
    public void Map_Today()
    {
        var card = ElevenLabsMapper.Map(Fixture(), Day);

        Assert.Equal(37.71m, card.Today);
        Assert.Equal(28.42m, card.ReadyToPayOut);
        Assert.Equal(14, card.Checked);
        Assert.Equal(14, card.Enabled);
        Assert.Equal(DateTimeOffset.Parse("2026-11-02T06:03:41.269Z"), card.CheckedAt);

        Assert.Equal(7, card.Last7.Count);
        Assert.Equal(new DateOnly(2026, 10, 27), card.Last7[0].Date);
        Assert.Equal(128.71m, card.Last7[0].Amount);
        Assert.Equal(Day, card.Last7[6].Date);
        Assert.Equal(37.71m, card.Last7[6].Amount);
        Assert.True(card.Last7[6].IsToday);
        Assert.False(card.Last7[5].IsToday);
        Assert.True(card.Last7[4].Partial);
        Assert.Equal(39.62m, card.Last7[4].Amount);
        Assert.False(card.Last7[3].Partial);
    }

    [Fact]
    public void Map_LatestFromYesterday_TodayIsNull()
    {
        var card = ElevenLabsMapper.Map(Fixture(), new DateOnly(2026, 11, 3));

        Assert.Null(card.Today);
        Assert.Null(card.Last7[6].Amount);
        Assert.False(card.Last7[6].Partial);
        Assert.True(card.Last7[6].IsToday);
        Assert.Equal(new DateOnly(2026, 10, 28), card.Last7[0].Date);
        Assert.Equal(28.42m, card.ReadyToPayOut);
    }

    [Fact]
    public void Map_CachedJsonJustAfterMidnight_TodayIsNullAndWindowMovesOn()
    {
        // The fetch from the evening of Nov 2 is all we have; the Mac is unreachable at 00:05 on Nov 3 (Chicago).
        var tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
        var evening = new DateTimeOffset(2026, 11, 2, 21, 41, 0, TimeSpan.FromHours(-6));
        var afterMidnight = new DateTimeOffset(2026, 11, 3, 0, 5, 0, TimeSpan.FromHours(-6));

        Assert.Equal(37.71m, ElevenLabsMapper.Map(Fixture(), evening, tz).Today);

        var card = ElevenLabsMapper.Map(Fixture(), afterMidnight, tz);
        Assert.Null(card.Today); // rendered as a dash, not yesterday's amount
        Assert.Equal(new DateOnly(2026, 11, 3), card.Last7[6].Date);
        Assert.True(card.Last7[6].IsToday);
        Assert.Null(card.Last7[6].Amount);
        Assert.Equal(37.71m, card.Last7[5].Amount); // yesterday's bar stays, no longer "today"
        Assert.False(card.Last7[5].IsToday);
    }

    [Fact]
    public void Map_DailyUnavailable_TodayIsNull()
    {
        var node = JsonNode.Parse(Fixture())!;
        node["latest"]!["dailyAvailable"] = false;

        var card = ElevenLabsMapper.Map(node.ToJsonString(), Day);

        Assert.Null(card.Today);
    }

    [Fact]
    public void Map_MissingSeriesDate_NullAmount()
    {
        var node = JsonNode.Parse(Fixture())!;
        var series = node["series"]!.AsArray();
        var idx = series.ToList().FindIndex(e => e!["date"]!.GetValue<string>() == "2026-10-29");
        series.RemoveAt(idx);

        var card = ElevenLabsMapper.Map(node.ToJsonString(), Day);

        Assert.Equal(7, card.Last7.Count);
        Assert.Equal(new DateOnly(2026, 10, 29), card.Last7[2].Date);
        Assert.Null(card.Last7[2].Amount);
        Assert.False(card.Last7[2].Partial);
        Assert.Equal(158.26m, card.Last7[1].Amount);
        Assert.Equal(115.42m, card.Last7[3].Amount);
    }

    [Fact]
    public void Map_NullSeriesAmount_NullAmount()
    {
        var node = JsonNode.Parse(Fixture())!;
        foreach (var e in node["series"]!.AsArray())
            if (e!["date"]!.GetValue<string>() == "2026-11-01") e["amount"] = null;

        var card = ElevenLabsMapper.Map(node.ToJsonString(), Day);

        Assert.Null(card.Last7[5].Amount);
    }

    [Fact]
    public void Map_WindowExcludesOlderDays()
    {
        var card = ElevenLabsMapper.Map(Fixture(), Day);

        Assert.DoesNotContain(card.Last7, d => d.Date == new DateOnly(2026, 10, 26));
    }
}
