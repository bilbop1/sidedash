using System.Text.Json;
using Sidedash.Core.Dates;

namespace Sidedash.Core.Push;

/// <summary>The once-a-day "Today" phone push: which Coming up items fall on today, and whether it is time to send.</summary>
public static class TodayDigest
{
    public const string Title = "Today";
    public const string ScriptPath = "/api/services/script/phone_push";

    /// <summary>
    /// One short line per item whose local day (in <paramref name="tz"/>) is today, ordered by time then kind, or null when
    /// nothing falls on today. Pass the full merged list (not the card's 6 rows), already filtered by done.json.
    /// Reminders with a time are left out: Home Assistant pushes each of those at its exact due time, so each reminder
    /// gets one push. All-day reminders stay, since this digest is their only push.
    /// </summary>
    public static IReadOnlyList<string>? Lines(IEnumerable<ComingUpItem> items, DateTimeOffset now, TimeZoneInfo tz)
    {
        var today = LocalDay(now, tz);
        var lines = items
            .Where(i => LocalDay(i.When, tz) == today)
            .Where(i => !(i.Kind == ItemKind.Reminder && i.HasTime))
            .OrderBy(i => i.When)
            .ThenBy(i => ComingUp.KindRank(i.Kind))
            .Select(Line)
            .ToList();
        return lines.Count == 0 ? null : lines;
    }

    /// <summary>True from <paramref name="pushHour"/>:00 local until midnight on any day not yet sent: an 8 AM push, with catch-up.</summary>
    public static bool ShouldSend(DateTimeOffset now, TimeZoneInfo tz, int pushHour, DateOnly? lastSent)
    {
        var local = TimeZoneInfo.ConvertTime(now, tz);
        return local.Hour >= Math.Clamp(pushHour, 0, 23) && lastSent != DateOnly.FromDateTime(local.DateTime);
    }

    /// <summary>
    /// The Home Assistant <c>script.phone_push</c> call that forwards to the phone: Pushover first, ntfy only if Pushover fails.
    /// </summary>
    public static (string Path, string Body) Command(string title, string message) =>
        (ScriptPath, JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["title"] = title,
            ["message"] = message,
        }));

    private static string Line(ComingUpItem i)
    {
        // Meta is "Test · MRKT 3730 · 1:45 pm" for school items, "5:00 pm" for timed reminders, a date for all-day items.
        var parts = i.HasTime
            ? i.Meta.Split('·', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(p => p != "Test").ToList()
            : [];
        var detail = parts.Count > 0 ? $" ({string.Join(", ", parts)})" : "";
        return i.Kind switch
        {
            ItemKind.Test => $"📝 Test: {i.Title}{detail}",
            ItemKind.School => $"📚 {i.Title}{detail}",
            ItemKind.Reminder => $"⏰ {i.Title}{detail}",
            ItemKind.Birthday => $"🎂 {i.Title}",
            _ => $"🎉 {i.Title}",
        };
    }

    private static DateOnly LocalDay(DateTimeOffset t, TimeZoneInfo tz) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(t, tz).DateTime);
}
