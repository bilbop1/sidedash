using System.Globalization;
using System.Text;

namespace Sidedash.Core.Dates;

public sealed record IcsEvent(string Uid, string Summary, DateTimeOffset Start, bool AllDay, string? Url);

/// <summary>Minimal iCalendar reader: VEVENT UID, SUMMARY, DTSTART and URL only. DTEND and VTIMEZONE are ignored.</summary>
public static class Ics
{
    public static IReadOnlyList<IcsEvent> Parse(string ics, TimeZoneInfo tz)
    {
        var events = new List<IcsEvent>();
        var zones = new Dictionary<string, TimeZoneInfo>(StringComparer.Ordinal);

        var inEvent = false;
        string uid = "", summary = "";
        string? url = null;
        DateTimeOffset? start = null;
        var allDay = false;

        foreach (var line in Unfold(ics))
        {
            if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                inEvent = true;
                uid = summary = "";
                url = null;
                start = null;
                allDay = false;
                continue;
            }

            if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                if (inEvent && start is { } s)
                    events.Add(new IcsEvent(uid, summary, s, allDay, url));
                inEvent = false;
                continue;
            }

            if (!inEvent || !TrySplit(line, out var name, out var parms, out var value))
                continue;

            switch (name)
            {
                case "UID": uid = value; break;
                case "SUMMARY": summary = Unescape(value); break;
                case "URL": url = value; break;
                case "DTSTART":
                    if (TryParseStart(value, parms, tz, zones, out var parsed, out var isDate))
                    {
                        start = parsed;
                        allDay = isDate;
                    }
                    break;
            }
        }

        return events;
    }

    private static IEnumerable<string> Unfold(string ics)
    {
        var lines = ics.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
        var current = new StringBuilder();
        var has = false;

        foreach (var raw in lines)
        {
            if (raw.Length > 0 && (raw[0] == ' ' || raw[0] == '\t'))
            {
                current.Append(raw, 1, raw.Length - 1);
                continue;
            }

            if (has) yield return current.ToString();
            current.Clear().Append(raw);
            has = true;
        }

        if (has) yield return current.ToString();
    }

    private static bool TrySplit(string line, out string name, out Dictionary<string, string> parms, out string value)
    {
        name = value = "";
        parms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // The first colon outside double quotes separates the name and parameters from the value.
        var inQuotes = false;
        var colon = -1;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') inQuotes = !inQuotes;
            else if (line[i] == ':' && !inQuotes) { colon = i; break; }
        }
        if (colon <= 0) return false;

        value = line[(colon + 1)..];
        var head = line[..colon].Split(';');
        name = head[0].ToUpperInvariant();
        foreach (var p in head.Skip(1))
        {
            var eq = p.IndexOf('=');
            if (eq > 0) parms[p[..eq]] = p[(eq + 1)..].Trim('"');
        }
        return true;
    }

    private static string Unescape(string s)
    {
        if (s.IndexOf('\\') < 0) return s;

        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '\\' && i + 1 < s.Length)
            {
                var next = s[i + 1];
                switch (next)
                {
                    case 'n' or 'N': sb.Append('\n'); i++; continue;
                    case ',' or ';' or '\\': sb.Append(next); i++; continue;
                }
            }
            sb.Append(s[i]);
        }
        return sb.ToString();
    }

    private static bool TryParseStart(
        string value, Dictionary<string, string> parms, TimeZoneInfo tz,
        Dictionary<string, TimeZoneInfo> zones, out DateTimeOffset result, out bool allDay)
    {
        result = default;
        value = value.Trim();
        allDay = parms.TryGetValue("VALUE", out var kind) && kind.Equals("DATE", StringComparison.OrdinalIgnoreCase);
        var ci = CultureInfo.InvariantCulture;

        if (allDay || value.Length == 8)
        {
            allDay = true;
            if (!DateTime.TryParseExact(value, "yyyyMMdd", ci, DateTimeStyles.None, out var d)) return false;
            result = new DateTimeOffset(d, tz.GetUtcOffset(d));
            return true;
        }

        if (value.EndsWith('Z'))
        {
            if (!DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss'Z'", ci,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc)) return false;
            result = new DateTimeOffset(utc, TimeSpan.Zero);
            return true;
        }

        if (!DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss", ci, DateTimeStyles.None, out var local)) return false;
        var zone = parms.TryGetValue("TZID", out var tzid) ? ResolveZone(tzid, tz, zones) : tz;
        result = new DateTimeOffset(local, zone.GetUtcOffset(local));
        return true;
    }

    private static TimeZoneInfo ResolveZone(string tzid, TimeZoneInfo fallback, Dictionary<string, TimeZoneInfo> cache)
    {
        if (cache.TryGetValue(tzid, out var cached)) return cached;

        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(tzid); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { zone = fallback; }

        cache[tzid] = zone;
        return zone;
    }
}
