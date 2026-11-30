using Sidedash.Core.Dates;

namespace Sidedash.Core.Tests.Dates;

public class HolidaysTests
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    private static DateOnly LocalDate(ComingUpItem i) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(i.When, Tz).DateTime);

    private static IReadOnlyList<ComingUpItem> Year(int year) =>
        Holidays.Between(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), Tz);

    private static DateOnly DateOf(IReadOnlyList<ComingUpItem> items, string title) =>
        LocalDate(Assert.Single(items, i => i.Title == title));

    [Fact]
    public void Holidays_2026()
    {
        var items = Holidays.Between(new DateOnly(2026, 1, 1), new DateOnly(2027, 12, 31), Tz);

        Assert.Contains(items, i => i.Title == "Election Day" && LocalDate(i) == new DateOnly(2026, 11, 3));
        Assert.Contains(items, i => i.Title == "Veterans Day" && LocalDate(i) == new DateOnly(2026, 11, 11));
        Assert.Contains(items, i => i.Title == "Thanksgiving" && LocalDate(i) == new DateOnly(2026, 11, 26));
        Assert.Contains(items, i => i.Title == "Mardi Gras" && LocalDate(i) == new DateOnly(2027, 2, 9));
        Assert.Contains(items, i => i.Title == "Memorial Day" && LocalDate(i) == new DateOnly(2027, 5, 31));
    }

    [Fact]
    public void Holidays_AllNineteenWithExpectedDates_2026()
    {
        var items = Year(2026);

        Assert.Equal(19, items.Count);
        Assert.Equal(new DateOnly(2026, 1, 1), DateOf(items, "New Year’s Day"));
        Assert.Equal(new DateOnly(2026, 1, 19), DateOf(items, "Martin Luther King Jr. Day"));
        Assert.Equal(new DateOnly(2026, 2, 14), DateOf(items, "Valentine’s Day"));
        Assert.Equal(new DateOnly(2026, 2, 16), DateOf(items, "Presidents’ Day"));
        Assert.Equal(new DateOnly(2026, 2, 17), DateOf(items, "Mardi Gras"));
        Assert.Equal(new DateOnly(2026, 5, 10), DateOf(items, "Mother’s Day"));
        Assert.Equal(new DateOnly(2026, 5, 25), DateOf(items, "Memorial Day"));
        Assert.Equal(new DateOnly(2026, 6, 19), DateOf(items, "Juneteenth"));
        Assert.Equal(new DateOnly(2026, 6, 21), DateOf(items, "Father’s Day"));
        Assert.Equal(new DateOnly(2026, 7, 4), DateOf(items, "Independence Day"));
        Assert.Equal(new DateOnly(2026, 9, 7), DateOf(items, "Labor Day"));
        Assert.Equal(new DateOnly(2026, 10, 12), DateOf(items, "Columbus Day"));
        Assert.Equal(new DateOnly(2026, 10, 31), DateOf(items, "Halloween"));
        Assert.Equal(new DateOnly(2026, 11, 3), DateOf(items, "Election Day"));
        Assert.Equal(new DateOnly(2026, 11, 11), DateOf(items, "Veterans Day"));
        Assert.Equal(new DateOnly(2026, 11, 26), DateOf(items, "Thanksgiving"));
        Assert.Equal(new DateOnly(2026, 12, 24), DateOf(items, "Christmas Eve"));
        Assert.Equal(new DateOnly(2026, 12, 25), DateOf(items, "Christmas Day"));
        Assert.Equal(new DateOnly(2026, 12, 31), DateOf(items, "New Year’s Eve"));
    }

    [Fact]
    public void Holidays_AreAllDayHolidayItemsAtLocalMidnightWithMeta()
    {
        var item = Assert.Single(
            Holidays.Between(new DateOnly(2026, 11, 11), new DateOnly(2026, 11, 11), Tz));

        Assert.Equal(ItemKind.Holiday, item.Kind);
        Assert.Equal("Veterans Day", item.Title);
        Assert.Equal("Wed, Nov 11", item.Meta);
        Assert.False(item.HasTime);
        Assert.Equal(new DateTimeOffset(2026, 11, 11, 0, 0, 0, TimeSpan.FromHours(-6)), item.When);
    }

    [Fact]
    public void Holidays_RangeIsInclusiveAndSortedByDate()
    {
        var items = Holidays.Between(new DateOnly(2026, 10, 31), new DateOnly(2026, 11, 11), Tz);

        Assert.Equal(new[] { "Halloween", "Election Day", "Veterans Day" }, items.Select(i => i.Title));
    }

    [Fact]
    public void Holidays_RangeCrossingYearBoundary_IncludesBothYears()
    {
        var items = Holidays.Between(new DateOnly(2026, 12, 25), new DateOnly(2027, 1, 8), Tz);

        Assert.Equal(new[] { "Christmas Day", "New Year’s Eve", "New Year’s Day" }, items.Select(i => i.Title));
        Assert.Equal(new DateOnly(2027, 1, 1), LocalDate(items[^1]));
    }

    [Fact]
    public void Holidays_EmptyRange() =>
        Assert.Empty(Holidays.Between(new DateOnly(2026, 11, 12), new DateOnly(2026, 11, 20), Tz));
}
