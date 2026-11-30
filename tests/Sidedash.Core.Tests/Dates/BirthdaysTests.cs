using Sidedash.Core.Dates;

namespace Sidedash.Core.Tests.Dates;

public class BirthdaysTests
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    private static DateOnly LocalDate(ComingUpItem i) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(i.When, Tz).DateTime);

    [Fact]
    public void Birthdays_TurnsAndDate()
    {
        var entries = new[] { new DateEntry("1", "Marcus", 11, 8, 2005, DateEntryKind.Birthday) };

        var item = Assert.Single(Birthdays.Between(entries, new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 16), Tz));

        Assert.Equal(ItemKind.Birthday, item.Kind);
        Assert.Equal("Marcus’s birthday", item.Title);
        Assert.Equal("Turns 21 · Sun, Nov 8", item.Meta);
        Assert.False(item.HasTime);
        Assert.Equal(new DateTimeOffset(2026, 11, 8, 0, 0, 0, TimeSpan.FromHours(-6)), item.When);
    }

    [Fact]
    public void Birthdays_NoYear_ShowsDateOnly()
    {
        var entries = new[] { new DateEntry("1", "Marcus", 11, 8, null, DateEntryKind.Birthday) };

        var item = Assert.Single(Birthdays.Between(entries, new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 16), Tz));

        Assert.Equal("Sun, Nov 8", item.Meta);
    }

    [Fact]
    public void Birthdays_OutsideRange_Excluded()
    {
        var entries = new[] { new DateEntry("1", "Marcus", 11, 8, 2005, DateEntryKind.Birthday) };

        Assert.Empty(Birthdays.Between(entries, new DateOnly(2026, 11, 9), new DateOnly(2026, 11, 23), Tz));
    }

    [Fact]
    public void Birthdays_Feb29_NonLeap()
    {
        var entries = new[] { new DateEntry("1", "Leap", 2, 29, 2004, DateEntryKind.Birthday) };

        var item = Assert.Single(Birthdays.Between(entries, new DateOnly(2027, 2, 20), new DateOnly(2027, 3, 5), Tz));

        Assert.Equal(new DateOnly(2027, 2, 28), LocalDate(item));
        Assert.Equal("Turns 23 · Sun, Feb 28", item.Meta);
    }

    [Fact]
    public void Birthdays_Feb29_LeapYear_StaysOnFeb29()
    {
        var entries = new[] { new DateEntry("1", "Leap", 2, 29, 2004, DateEntryKind.Birthday) };

        var item = Assert.Single(Birthdays.Between(entries, new DateOnly(2028, 2, 20), new DateOnly(2028, 3, 5), Tz));

        Assert.Equal(new DateOnly(2028, 2, 29), LocalDate(item));
    }

    [Fact]
    public void Birthdays_CrossingYearBoundary()
    {
        var entries = new[] { new DateEntry("1", "Ava", 1, 3, 2000, DateEntryKind.Birthday) };

        var item = Assert.Single(Birthdays.Between(entries, new DateOnly(2026, 12, 25), new DateOnly(2027, 1, 8), Tz));

        Assert.Equal(new DateOnly(2027, 1, 3), LocalDate(item));
        Assert.Equal("Turns 27 · Sun, Jan 3", item.Meta);
    }

    [Fact]
    public void Custom_BecomesHolidayKindWithNameAsTitle()
    {
        var entries = new[] { new DateEntry("1", "Family reunion", 11, 14, null, DateEntryKind.Custom) };

        var item = Assert.Single(Birthdays.Between(entries, new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 16), Tz));

        Assert.Equal(ItemKind.Holiday, item.Kind);
        Assert.Equal("Family reunion", item.Title);
        Assert.Equal("Sat, Nov 14", item.Meta);
        Assert.False(item.HasTime);
    }

    [Fact]
    public void Custom_WithYear_IsOneOff()
    {
        var entries = new[] { new DateEntry("1", "Trip", 11, 14, 2026, DateEntryKind.Custom) };

        Assert.Single(Birthdays.Between(entries, new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 16), Tz));
        Assert.Empty(Birthdays.Between(entries, new DateOnly(2027, 11, 2), new DateOnly(2027, 11, 16), Tz));
    }

    [Fact]
    public void Custom_WithoutYear_RepeatsYearly()
    {
        var entries = new[] { new DateEntry("1", "Reunion", 11, 14, null, DateEntryKind.Custom) };

        Assert.Single(Birthdays.Between(entries, new DateOnly(2027, 11, 2), new DateOnly(2027, 11, 16), Tz));
    }

    [Fact]
    public void Birthdays_SortedByDate()
    {
        var entries = new[]
        {
            new DateEntry("1", "B", 11, 10, 2000, DateEntryKind.Birthday),
            new DateEntry("2", "A", 11, 5, 2000, DateEntryKind.Birthday),
        };

        var items = Birthdays.Between(entries, new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 16), Tz);

        Assert.Equal(new[] { "A’s birthday", "B’s birthday" }, items.Select(i => i.Title));
    }
}
