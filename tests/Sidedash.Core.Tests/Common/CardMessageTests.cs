using System.Text.Json;
using Sidedash.Core.Common;

namespace Sidedash.Core.Tests.Common;

public class CardMessageTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 21, 41, 0, TimeSpan.FromHours(-6));
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    [Fact]
    public void SerializesEnvelopeWithTypeFirst()
    {
        var json = CardMessage.Serialize(new CardMessage("weather", null, null, true, "waiting for data"));
        Assert.Equal(
            "{\"type\":\"card\",\"card\":\"weather\",\"data\":null,\"updatedAt\":null,\"stale\":true,\"updatedText\":\"waiting for data\"}",
            json);
    }

    [Fact]
    public void SerializesDataCamelCase()
    {
        var json = CardMessage.Serialize(new CardMessage("pc", new { CpuTemp = 41 }, Now, false, null));
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(41, doc.RootElement.GetProperty("data").GetProperty("cpuTemp").GetInt32());
        Assert.Equal("2026-11-02T21:41:00-06:00", doc.RootElement.GetProperty("updatedAt").GetString());
    }

    [Fact]
    public void FromNeverSucceededIsWaitingForData()
    {
        var m = CardMessage.From("weather", new SourceState<string>(), Now, Interval);
        Assert.Equal("weather", m.Card);
        Assert.Null(m.Data);
        Assert.Null(m.UpdatedAt);
        Assert.True(m.Stale);
        Assert.Equal("waiting for data", m.UpdatedText);
    }

    [Fact]
    public void FromFreshHasNoUpdatedText()
    {
        var s = new SourceState<string>();
        s.Succeed("sunny", Now);
        var m = CardMessage.From("weather", s, Now.AddMinutes(5), Interval);
        Assert.Equal("sunny", m.Data);
        Assert.Equal(Now, m.UpdatedAt);
        Assert.False(m.Stale);
        Assert.Null(m.UpdatedText);
    }

    [Fact]
    public void FromStaleKeepsLastGoodAndReportsAge()
    {
        var s = new SourceState<string>();
        s.Succeed("sunny", Now);
        s.Fail();
        var m = CardMessage.From("weather", s, Now.AddHours(2), Interval);
        Assert.Equal("sunny", m.Data);
        Assert.True(m.Stale);
        Assert.Equal("updated 2h ago", m.UpdatedText);
    }
}
