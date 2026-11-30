namespace Sidedash.Core.Common;

public static class Countdown
{
    public static string Text(DateTimeOffset now, DateTimeOffset when, TimeZoneInfo tz)
    {
        var days = DayDiff(now, when, tz);
        return days <= 0 ? "today" : $"{days}d";
    }

    public static bool IsSoon(DateTimeOffset now, DateTimeOffset when, TimeZoneInfo tz) =>
        DayDiff(now, when, tz) <= 1;

    internal static int DayDiff(DateTimeOffset from, DateTimeOffset to, TimeZoneInfo tz) =>
        LocalDay(to, tz).DayNumber - LocalDay(from, tz).DayNumber;

    private static DateOnly LocalDay(DateTimeOffset t, TimeZoneInfo tz) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(t, tz).DateTime);
}
