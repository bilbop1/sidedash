namespace Sidedash.Core.Common;

public static class RelativeTime
{
    public static string Ago(DateTimeOffset now, DateTimeOffset then, TimeZoneInfo tz)
    {
        var days = Countdown.DayDiff(then, now, tz);
        if (days <= 0) return "today";
        if (days < 7) return $"{days}d";
        if (days < 35) return $"{days / 7} wk";
        if (days < 365) return $"{days / 30} mo";
        return $"{days / 365} yr";
    }

    public static string Short(DateTimeOffset now, DateTimeOffset then)
    {
        var elapsed = now - then;
        if (elapsed < TimeSpan.FromMinutes(1)) return "just now";
        if (elapsed < TimeSpan.FromHours(1)) return $"{(int)elapsed.TotalMinutes}m";
        if (elapsed < TimeSpan.FromDays(1)) return $"{(int)elapsed.TotalHours}h";
        return $"{(int)elapsed.TotalDays}d";
    }
}
