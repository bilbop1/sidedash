using System.Globalization;

namespace Sidedash.Core.Dates;

/// <summary>US holiday calendar (plus Mardi Gras) as all-day items.</summary>
public static class Holidays
{
    /// <summary>All holidays with a date in [from, to], both inclusive, ordered by date.</summary>
    public static IReadOnlyList<ComingUpItem> Between(DateOnly from, DateOnly to, TimeZoneInfo tz)
    {
        var items = new List<ComingUpItem>();

        for (var year = from.Year; year <= to.Year; year++)
        {
            foreach (var (title, date) in ForYear(year))
            {
                if (date < from || date > to) continue;
                items.Add(AllDay(ItemKind.Holiday, title, date, tz));
            }
        }

        return items.OrderBy(i => i.When).ToList();
    }

    /// <summary>Builds an all-day item at local midnight of <paramref name="date"/> with the "ddd, MMM d" meta.</summary>
    internal static ComingUpItem AllDay(ItemKind kind, string title, DateOnly date, TimeZoneInfo tz) =>
        new(kind, title, Meta(date), LocalMidnight(date, tz), false);

    internal static string Meta(DateOnly date) =>
        date.ToString("ddd, MMM d", CultureInfo.InvariantCulture);

    internal static DateTimeOffset LocalMidnight(DateOnly date, TimeZoneInfo tz)
    {
        var local = date.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, tz.GetUtcOffset(local));
    }

    private static IEnumerable<(string Title, DateOnly Date)> ForYear(int y)
    {
        yield return ("New Year’s Day", new DateOnly(y, 1, 1));
        yield return ("Martin Luther King Jr. Day", NthWeekday(y, 1, DayOfWeek.Monday, 3));
        yield return ("Valentine’s Day", new DateOnly(y, 2, 14));
        yield return ("Presidents’ Day", NthWeekday(y, 2, DayOfWeek.Monday, 3));
        yield return ("Mardi Gras", Easter(y).AddDays(-47));
        yield return ("Mother’s Day", NthWeekday(y, 5, DayOfWeek.Sunday, 2));
        yield return ("Memorial Day", LastWeekday(y, 5, DayOfWeek.Monday));
        yield return ("Juneteenth", new DateOnly(y, 6, 19));
        yield return ("Father’s Day", NthWeekday(y, 6, DayOfWeek.Sunday, 3));
        yield return ("Independence Day", new DateOnly(y, 7, 4));
        yield return ("Labor Day", NthWeekday(y, 9, DayOfWeek.Monday, 1));
        yield return ("Columbus Day", NthWeekday(y, 10, DayOfWeek.Monday, 2));
        yield return ("Halloween", new DateOnly(y, 10, 31));
        yield return ("Election Day", NthWeekday(y, 11, DayOfWeek.Monday, 1).AddDays(1));
        yield return ("Veterans Day", new DateOnly(y, 11, 11));
        yield return ("Thanksgiving", NthWeekday(y, 11, DayOfWeek.Thursday, 4));
        yield return ("Christmas Eve", new DateOnly(y, 12, 24));
        yield return ("Christmas Day", new DateOnly(y, 12, 25));
        yield return ("New Year’s Eve", new DateOnly(y, 12, 31));
    }

    private static DateOnly NthWeekday(int year, int month, DayOfWeek day, int n)
    {
        var first = new DateOnly(year, month, 1);
        var offset = ((int)day - (int)first.DayOfWeek + 7) % 7;
        return first.AddDays(offset + 7 * (n - 1));
    }

    private static DateOnly LastWeekday(int year, int month, DayOfWeek day)
    {
        var last = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        var back = ((int)last.DayOfWeek - (int)day + 7) % 7;
        return last.AddDays(-back);
    }

    /// <summary>Western Easter Sunday via the anonymous Gregorian algorithm.</summary>
    private static DateOnly Easter(int year)
    {
        var a = year % 19;
        var b = year / 100;
        var c = year % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = (19 * a + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + 2 * e + 2 * i - h - k) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var month = (h + l - 7 * m + 114) / 31;
        var day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, day);
    }
}
