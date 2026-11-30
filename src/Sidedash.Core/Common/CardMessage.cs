using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sidedash.Core.Common;

public sealed record CardMessage(string Card, object? Data, DateTimeOffset? UpdatedAt, bool Stale, string? UpdatedText)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    [JsonPropertyOrder(-1)]
    public string Type => "card";

    public static string Serialize(CardMessage m) => JsonSerializer.Serialize(m, Options);

    public static CardMessage From<T>(string card, SourceState<T> s, DateTimeOffset now, TimeSpan interval)
    {
        var stale = s.IsStale(now, interval);
        string? text = null;
        if (stale)
            text = s.LastSuccess is { } last
                ? $"updated {RelativeTime.Short(now, last)} ago"
                : "waiting for data";
        return new CardMessage(card, s.LastGood, s.LastSuccess, stale, text);
    }
}

/// <summary>The <c>pc</c> card: the strip of machine vitals. <paramref name="GpuTempC"/> is null when no NVIDIA GPU is reported.</summary>
public sealed record PcCard(int CpuPct, int? GpuTempC, int FreeGb, bool Online);

/// <summary>The <c>media</c> card. The page interpolates progress between messages from <paramref name="PositionSec"/>.</summary>
public sealed record MediaCard(
    string Title, string Artist, string App, double PositionSec, double DurationSec, bool Playing, string? ArtDataUri);

/// <summary>The <c>shortcuts</c> card: state behind the mic, Sunshade and focus keys.</summary>
public sealed record ShortcutsCard(
    bool MicMuted, bool SunshadeAvailable, bool SunshadeOn, DateTimeOffset? FocusEndsAt, bool FocusJustEnded, int FocusMinutes);
