using System.Globalization;

namespace Sidedash.Core.Dates;

/// <summary>Turns user-entered dates into all-day birthday and custom-holiday items.</summary>
public static class Birthdays
{
    private const string Apostrophe = "’";

    /// <summary>Items with a date in [from, to], both inclusive, ordered by date.</summary>
    public static IReadOnlyList<ComingUpItem> Between(
        IEnumerable<DateEntry> entries, DateOnly from, DateOnly to, TimeZoneInfo tz)
    {
        var list = entries as IReadOnlyCollection<DateEntry> ?? entries.ToList();
        var items = new List<ComingUpItem>();

        for (var year = from.Year; year <= to.Year; year++)
        {
            foreach (var entry in list)
            {
                if (!TryOccurrence(entry, year, out var date) || date < from || date > to) continue;

                items.Add(entry.Kind == DateEntryKind.Birthday
                    ? Birthday(entry, year, date, tz)
                    : Holidays.AllDay(ItemKind.Holiday, entry.Name, date, tz));
            }
        }

        return items.OrderBy(i => i.When).ToList();
    }

    private static bool TryOccurrence(DateEntry entry, int year, out DateOnly date)
    {
        date = default;
        if (entry.Month is < 1 or > 12 || entry.Day < 1) return false;

        if (entry.Kind == DateEntryKind.Custom && entry.Year is { } oneOff && oneOff != year) return false;
        if (entry.Kind == DateEntryKind.Birthday && entry.Year is { } born && year < born) return false;

        var daysInMonth = DateTime.DaysInMonth(year, entry.Month);
        var day = entry.Day;
        if (day > daysInMonth)
        {
            // Feb 29 falls back to Feb 28 in non-leap years; anything else is invalid.
            if (entry.Month == 2 && day == 29) day = daysInMonth;
            else return false;
        }

        date = new DateOnly(year, entry.Month, day);
        return true;
    }

    private static ComingUpItem Birthday(DateEntry entry, int year, DateOnly date, TimeZoneInfo tz)
    {
        var weekday = Holidays.Meta(date); // "Sun, Nov 15": the window is 90 days, a bare weekday is ambiguous
        var meta = entry.Year is { } born ? $"Turns {year - born} · {weekday}" : weekday;
        return new ComingUpItem(
            ItemKind.Birthday,
            $"{entry.Name}{Apostrophe}s birthday",
            meta,
            Holidays.LocalMidnight(date, tz),
            false);
    }
}
