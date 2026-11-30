using System.Globalization;
using System.Text.Json;

namespace Sidedash.Core.Earnings;

public static class ElevenLabsMapper
{
    private const int WindowDays = 7;

    /// <summary>
    /// Maps the cached dashboard JSON against the current local day. Called on every post (not only after a fetch), so a
    /// failed fetch after midnight still shows "today" as empty and the 7-day window moves on.
    /// </summary>
    public static EarningsCard Map(string json, DateTimeOffset now, TimeZoneInfo tz) =>
        Map(json, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, tz).DateTime));

    public static EarningsCard Map(string json, DateOnly today)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var latest = root.GetProperty("latest");
        var latestDate = ParseDate(latest.GetProperty("date").GetString());
        var dailyAvailable = latest.TryGetProperty("dailyAvailable", out var da) && da.ValueKind == JsonValueKind.True;

        decimal? todayAmount = null;
        if (latestDate == today && dailyAvailable)
            todayAmount = ReadDecimal(latest, "dailyTotal");

        var byDate = new Dictionary<DateOnly, (decimal? Amount, bool Partial)>();
        if (root.TryGetProperty("series", out var series) && series.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in series.EnumerateArray())
            {
                var date = ParseDate(entry.GetProperty("date").GetString());
                if (date is null) continue;
                var partial = entry.TryGetProperty("partial", out var p) && p.ValueKind == JsonValueKind.True;
                byDate[date.Value] = (ReadDecimal(entry, "amount"), partial);
            }
        }

        var last7 = new List<EarningsDay>(WindowDays);
        for (var offset = WindowDays - 1; offset >= 0; offset--)
        {
            var date = today.AddDays(-offset);
            last7.Add(byDate.TryGetValue(date, out var hit)
                ? new EarningsDay(date, hit.Amount, hit.Partial, date == today)
                : new EarningsDay(date, null, false, date == today));
        }

        DateTimeOffset? checkedAt = null;
        if (latest.TryGetProperty("finishedAt", out var fin) && fin.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(fin.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
            checkedAt = parsed;

        var enabled = root.GetProperty("summary").GetProperty("enabledCount").GetInt32();

        return new EarningsCard(
            todayAmount,
            ReadDecimal(latest, "eligibleTotal") ?? 0m,
            latest.GetProperty("successfulCount").GetInt32(),
            enabled,
            checkedAt,
            last7);
    }

    private static decimal? ReadDecimal(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;

    private static DateOnly? ParseDate(string? s) =>
        DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
