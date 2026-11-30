using System.Globalization;
using System.Text.Json;

namespace Sidedash.Core.Dates;

/// <summary>Home Assistant <c>todo.reminders</c> items (open, with a due date) as Coming up reminders.</summary>
public static class HaReminders
{
    public const string EntityId = "todo.reminders";

    /// <summary>The <c>todo.get_items</c> service call; <c>?return_response</c> makes HA return the items.</summary>
    public static (string Path, string Body) Command { get; } =
        ("/api/services/todo/get_items?return_response",
            JsonSerializer.Serialize(new Dictionary<string, string> { ["entity_id"] = EntityId, ["status"] = "needs_action" }));

    /// <summary>
    /// Parses the service response. A date-only <c>due</c> is all-day; a datetime is timed and shown in <paramref name="tz"/>.
    /// Items without a usable due date or summary, or not <c>needs_action</c>, are skipped. Returns null when the response
    /// is not the expected shape, so the caller can keep the last good items.
    /// </summary>
    public static IReadOnlyList<ComingUpItem>? Parse(string json, TimeZoneInfo tz)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("service_response", out var sr) || sr.ValueKind != JsonValueKind.Object ||
                !sr.TryGetProperty(EntityId, out var entity) || entity.ValueKind != JsonValueKind.Object ||
                !entity.TryGetProperty("items", out var list) || list.ValueKind != JsonValueKind.Array)
                return null;

            var items = new List<ComingUpItem>();
            foreach (var e in list.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object) continue;
                var summary = Str(e, "summary")?.Trim();
                var due = Str(e, "due");
                var status = Str(e, "status");
                if (string.IsNullOrEmpty(summary) || due is null) continue;
                if (status is not null && status != "needs_action") continue;
                if (Item(summary, due, tz) is { } item) items.Add(item);
            }
            return items;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ComingUpItem? Item(string summary, string due, TimeZoneInfo tz)
    {
        if (DateOnly.TryParseExact(due, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return Holidays.AllDay(ItemKind.Reminder, summary, date, tz);

        if (!DateTime.TryParse(due, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt)) return null;

        DateTimeOffset when = dt.Kind switch
        {
            DateTimeKind.Unspecified => new DateTimeOffset(dt, tz.GetUtcOffset(dt)), // no offset: HA local time
            _ => DateTimeOffset.Parse(due, CultureInfo.InvariantCulture),
        };
        var local = TimeZoneInfo.ConvertTime(when, tz);
        var meta = local.ToString("h:mm tt", CultureInfo.InvariantCulture).ToLowerInvariant();
        return new ComingUpItem(ItemKind.Reminder, summary, meta, local, true);
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
