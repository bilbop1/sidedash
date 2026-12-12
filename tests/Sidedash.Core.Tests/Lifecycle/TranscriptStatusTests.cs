using System.Text;
using System.Text.Json;
using Sidedash.Core.Lifecycle;
using Sidedash.Core.Storage;

namespace Sidedash.Core.Tests.Lifecycle;

public sealed class TranscriptStatusTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1000);
    private static JsonElement Command(string op, object? minutes = null) =>
        JsonSerializer.SerializeToElement(new { op, minutes });

    private static TranscriptStatus Status(string state, int seconds = 0, double updated = 1000)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { state, seconds, updated });
        using var input = new MemoryStream(bytes);
        return TranscriptStatus.Read(input, Now);
    }

    [Fact]
    public void ControlsAreOptIn()
    {
        Assert.False(new SidedashConfig().DeckTranscriptEnabled);
        var enabled = JsonSerializer.Deserialize<SidedashConfig>(
            """{"deckTranscriptEnabled":true}""", JsonSerializerOptions.Web);
        Assert.True(enabled!.DeckTranscriptEnabled);
    }

    [Fact]
    public void OnlyAnExplicitStartCanEnableAnInstalledIdleHelper()
    {
        var off = TranscriptStatus.Off(true);
        Assert.Null(TranscriptStatus.Off(false).Arguments(Command("start")));
        Assert.Null(off.Arguments(Command("copy", 2)));
        Assert.Null(off.Arguments(Command("stop")));
        Assert.Null(off.Arguments(Command("start capture")));
        Assert.Equal(new[] { "start" }, off.Arguments(Command("start")));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void CopyRequiresTheWholeWindow(int minutes)
    {
        int duration = minutes * 60;
        var copy = Command("copy", minutes);
        Assert.Null(Status("ready", duration - 1).Arguments(copy));
        Assert.Equal(new[] { "copy", minutes.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            Status("ready", duration).Arguments(copy));
    }

    [Theory]
    [InlineData("buffering")]
    [InlineData("copying")]
    [InlineData("paused")]
    [InlineData("error")]
    public void StopRemainsAvailableWhenCopyIsBlocked(string state)
    {
        var snapshot = Status(state, 300);
        Assert.Null(snapshot.Arguments(Command("copy", 2)));
        Assert.Null(snapshot.Arguments(Command("start")));
        Assert.Equal(new[] { "stop" }, snapshot.Arguments(Command("stop")));
    }

    [Fact]
    public void MalformedRequestsCannotInjectAdditionalArguments()
    {
        var ready = Status("ready", 300);
        Assert.Null(ready.Arguments(Command("copy", 1)));
        Assert.Null(ready.Arguments(Command("copy", 6)));
        Assert.Null(ready.Arguments(Command("copy", 2.5)));
        Assert.Null(ready.Arguments(Command("copy", "2 start")));
        Assert.Null(ready.Arguments(Command("copy")));
        Assert.Null(ready.Arguments(Command("shutdown")));
        Assert.Null(ready.Arguments(default));
    }

    [Fact]
    public void MissingStaleOrInvalidStatusCannotSupplyAudio()
    {
        var copy = Command("copy", 2);
        Assert.Null(Status("ready", 300, 992).Arguments(copy));
        Assert.Null(Status("ready", 300, 1002).Arguments(copy));
        Assert.Null(Status("unknown", 300).Arguments(copy));
        Assert.Null(Status("ready", 301).Arguments(copy));
        using var input = new MemoryStream(Encoding.UTF8.GetBytes("{"));
        Assert.Null(TranscriptStatus.Read(input, Now).Arguments(copy));
    }

    [Fact]
    public void StatusIgnoresExtraWorkerFields()
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(
            """{"state":"ready","seconds":240,"updated":1000,"notice":"Copied","text":"omitted","session":"opaque"}"""));
        var state = TranscriptStatus.Read(input, Now);
        Assert.Equal(new TranscriptStatus(true, "ready", 240, 1000, "Copied"), state);
        var json = JsonSerializer.Serialize(state, JsonSerializerOptions.Web);
        Assert.DoesNotContain("omitted", json);
        Assert.DoesNotContain("opaque", json);
    }
}
