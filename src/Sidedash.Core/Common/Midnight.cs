namespace Sidedash.Core.Common;

public static class Midnight
{
    /// <summary>
    /// How long until 5 seconds past the next local midnight in <paramref name="tz"/>. Computed from the zone's own rules, so a
    /// 23 or 25 hour day (DST) still lands just after midnight. A midnight that does not exist (some zones skip it) uses 01:00.
    /// </summary>
    public static TimeSpan Until(DateTimeOffset now, TimeZoneInfo tz)
    {
        var local = TimeZoneInfo.ConvertTime(now, tz).DateTime;
        var target = local.Date.AddDays(1).AddSeconds(5);
        if (tz.IsInvalidTime(target)) target = target.AddHours(1);
        var delay = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(target, tz), TimeSpan.Zero) - now;
        return delay < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : delay;
    }
}
