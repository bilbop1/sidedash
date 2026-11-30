using Sidedash.Core.Common;

namespace Sidedash.Core.Dates;

public enum ItemKind { School, Test, Birthday, Holiday, Reminder }

/// <summary>A Coming up item. <paramref name="Id"/> is the Canvas UID for school items (used to check them off), null otherwise.</summary>
public sealed record ComingUpItem(ItemKind Kind, string Title, string Meta, DateTimeOffset When, bool HasTime, string? Id = null);

/// <summary>A display row for the Coming up card. <paramref name="Kind"/> is the lowercase <see cref="ItemKind"/> name; <paramref name="Id"/> is set when the row can be checked off.</summary>
public sealed record ComingUpRow(string Kind, string Title, string Meta, string Countdown, bool Soon, string? Id = null);

/// <summary>The last good Canvas items. <paramref name="At"/> is when they were downloaded; null if never. <paramref name="Configured"/> is false when no feed URL is stored.</summary>
public sealed record SchoolFeed(IReadOnlyList<ComingUpItem> Items, DateTimeOffset? At, bool Configured)
{
    public static SchoolFeed Empty { get; } = new([], null, false);
}

/// <summary>The <c>comingUp</c> card payload. <paramref name="CanvasText"/> is set (e.g. "Canvas updated 2h ago") only when the feed is stale.</summary>
public sealed record ComingUpCard(IReadOnlyList<ComingUpRow> Rows, DateTimeOffset? CanvasAt, string? CanvasText);

public static class ComingUp
{
    /// <summary>
    /// Composes the card from the cached school items, holidays and the user's dates against <paramref name="now"/>.
    /// Nothing here touches the network, so it can run on every post: countdowns follow the clock and holidays,
    /// birthdays and new dates show even while Canvas is unreachable. School items whose id is in <paramref name="done"/>
    /// (checked off on the dash) are left out.
    /// </summary>
    public static ComingUpCard Build(
        SchoolFeed school, IEnumerable<DateEntry> dates, DateTimeOffset now, TimeZoneInfo tz, TimeSpan canvasStaleAfter,
        IReadOnlySet<string>? done = null, IEnumerable<ComingUpItem>? reminders = null)
    {
        var items = Items(school, dates, now, tz, done, reminders);
        var rows = Compose(items, now, tz);

        string? text = null;
        if (school.Configured)
        {
            if (school.At is not { } at) text = "Canvas not loaded yet";
            else if (now - at > canvasStaleAfter) text = $"Canvas updated {RelativeTime.Short(now, at)} ago";
        }
        return new ComingUpCard(rows, school.At, text);
    }

    /// <summary>
    /// Every item in the window before trimming to rows: school items not in <paramref name="done"/>, Home Assistant
    /// reminders (completed in HA, so done.json does not apply), holidays and the user's dates. The "Today" push reads this.
    /// </summary>
    public static List<ComingUpItem> Items(
        SchoolFeed school, IEnumerable<DateEntry> dates, DateTimeOffset now, TimeZoneInfo tz,
        IReadOnlySet<string>? done = null, IEnumerable<ComingUpItem>? reminders = null)
    {
        var today = LocalDay(now, tz);
        var to = today.AddDays(WindowDays + 1);
        var items = new List<ComingUpItem>(
            done is null ? school.Items : school.Items.Where(i => i.Id is null || !done.Contains(i.Id)));
        if (reminders is not null) items.AddRange(reminders);
        items.AddRange(Holidays.Between(today, to, tz));
        items.AddRange(Birthdays.Between(dates, today, to, tz));
        return items;
    }

    /// <summary>How far ahead the card looks. Far enough that checking items off pulls later ones up instead of leaving gaps.</summary>
    private const int WindowDays = 90;

    /// <summary>Tests inside this many days always get a row, even past the row limit.</summary>
    private const int ProtectTestDays = 14;

    /// <summary>
    /// Keeps items from today through today + 90 days (local), drops timed items already past,
    /// sorts by time then kind, and trims to <paramref name="maxRows"/> without cutting tests due within 14 days.
    /// </summary>
    public static IReadOnlyList<ComingUpRow> Compose(
        IEnumerable<ComingUpItem> items, DateTimeOffset now, TimeZoneInfo tz, int maxRows = 6)
    {
        var today = LocalDay(now, tz);
        var last = today.AddDays(WindowDays);
        var protectUntil = today.AddDays(ProtectTestDays);

        var kept = items
            .Where(i =>
            {
                var day = LocalDay(i.When, tz);
                if (day < today || day > last) return false;
                return !i.HasTime || i.When >= now;
            })
            .OrderBy(i => i.When)
            .ThenBy(i => KindRank(i.Kind))
            .ToList();

        if (kept.Count > maxRows)
        {
            bool Protected(ComingUpItem i) => i.Kind == ItemKind.Test && LocalDay(i.When, tz) <= protectUntil;
            var tests = kept.Where(Protected).Take(maxRows).ToList();
            var rest = kept.Where(i => !Protected(i)).Take(maxRows - tests.Count);
            kept = tests.Concat(rest)
                .OrderBy(i => i.When)
                .ThenBy(i => KindRank(i.Kind))
                .ToList();
        }

        return kept
            .Select(i => new ComingUpRow(
                i.Kind.ToString().ToLowerInvariant(),
                i.Title,
                i.Meta,
                Countdown.Text(now, i.When, tz),
                Countdown.IsSoon(now, i.When, tz),
                i.Id))
            .ToList();
    }

    /// <summary>Same-time tie-break: tests, then school items and reminders, then birthdays, then holidays.</summary>
    internal static int KindRank(ItemKind kind) => kind switch
    {
        ItemKind.Test => 0,
        ItemKind.School or ItemKind.Reminder => 1,
        ItemKind.Birthday => 2,
        _ => 3,
    };

    private static DateOnly LocalDay(DateTimeOffset t, TimeZoneInfo tz) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(t, tz).DateTime);
}
