using System.Globalization;
using System.Text.Json;

namespace Sidedash.Core.Lifecycle;

/// <summary>Only status fields cross the WebView bridge, never the audio or the copied text.</summary>
public sealed record TranscriptStatus(bool Available, string State, int Seconds, double Updated, string Notice)
{
    public static TranscriptStatus Off(bool available) => new(available, "off", 0, 0, "");

    public static TranscriptStatus Read(Stream stream, DateTimeOffset now)
    {
        try
        {
            using var status = JsonDocument.Parse(stream);
            var root = status.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("updated", out var stamp) || stamp.ValueKind != JsonValueKind.Number ||
                !stamp.TryGetDouble(out var updated) || !double.IsFinite(updated) ||
                now.ToUnixTimeMilliseconds() / 1000d - updated is < -1 or >= 8 ||
                !root.TryGetProperty("state", out var s) || s.ValueKind != JsonValueKind.String ||
                s.GetString() is not { } state ||
                state is not ("off" or "buffering" or "ready" or "paused" or "copying" or "error"))
                return Off(true);

            int seconds = root.TryGetProperty("seconds", out var n) && n.ValueKind == JsonValueKind.Number
                && n.TryGetInt32(out var value) && value is >= 0 and <= 300 ? value : 0;
            string notice = root.TryGetProperty("notice", out var msg) && msg.ValueKind == JsonValueKind.String
                && msg.GetString() is { Length: <= 160 } text ? text : "";
            return new(true, state, seconds, updated, notice);
        }
        catch (JsonException)
        {
            return Off(true);
        }
    }

    /// <summary>Only fixed verbs and whole, fully buffered durations may reach the local helper.</summary>
    public string[]? Arguments(JsonElement args)
    {
        if (!Available || args.ValueKind != JsonValueKind.Object ||
            !args.TryGetProperty("op", out var op) || op.ValueKind != JsonValueKind.String) return null;
        return op.GetString() switch
        {
            "start" when State == "off" => ["start"],
            "stop" when State != "off" => ["stop"],
            "copy" when State == "ready" && args.TryGetProperty("minutes", out var m) &&
                m.ValueKind == JsonValueKind.Number && m.TryGetInt32(out var minutes) &&
                minutes is >= 2 and <= 5 && Seconds >= minutes * 60 =>
                ["copy", minutes.ToString(CultureInfo.InvariantCulture)],
            _ => null
        };
    }
}
