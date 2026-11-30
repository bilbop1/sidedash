using System.Text.Json;
using Sidedash.Core.Common;

namespace Sidedash.Core.Tests.Common;

public class ExtraCardTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 21, 41, 0, TimeSpan.FromHours(-6));

    [Fact]
    public void PcCard_Serializes_CamelCase()
    {
        var json = CardMessage.Serialize(new CardMessage("pc", new PcCard(12, null, 301, true), Now, false, null));
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement.GetProperty("data");
        Assert.Equal(12, data.GetProperty("cpuPct").GetInt32());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("gpuTempC").ValueKind);
        Assert.Equal(301, data.GetProperty("freeGb").GetInt32());
        Assert.True(data.GetProperty("online").GetBoolean());
    }

    [Fact]
    public void ShortcutsCard_Serializes_FocusEndsAt_Iso()
    {
        var ends = new DateTimeOffset(2026, 11, 3, 10, 25, 0, TimeSpan.FromHours(-6));
        var json = CardMessage.Serialize(new CardMessage("shortcuts", new ShortcutsCard(true, false, false, ends, true, 40), Now, false, null));
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement.GetProperty("data");
        Assert.Equal("2026-11-03T10:25:00-06:00", data.GetProperty("focusEndsAt").GetString());
        Assert.True(data.GetProperty("micMuted").GetBoolean());
        Assert.False(data.GetProperty("sunshadeAvailable").GetBoolean());
        Assert.True(data.GetProperty("focusJustEnded").GetBoolean());
        Assert.Equal(40, data.GetProperty("focusMinutes").GetInt32());
    }

    [Fact]
    public void MediaCard_Serializes_PageFieldNames()
    {
        var json = CardMessage.Serialize(new CardMessage("media", new MediaCard("T", "A", "Spotify", 1.5, 200, true, null), Now, false, null));
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement.GetProperty("data");
        Assert.Equal(1.5, data.GetProperty("positionSec").GetDouble());
        Assert.Equal(200, data.GetProperty("durationSec").GetDouble());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("artDataUri").ValueKind);
    }
}
