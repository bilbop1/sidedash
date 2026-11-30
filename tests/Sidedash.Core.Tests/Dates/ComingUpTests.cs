using Sidedash.Core.Dates;

namespace Sidedash.Core.Tests.Dates;

public class ComingUpTests
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly TimeSpan Cst = TimeSpan.FromHours(-6);
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 21, 41, 0, Cst);

    private static ComingUpItem Timed(ItemKind kind, string title, int day, int hour = 10) =>
        new(kind, title, "", new DateTimeOffset(2026, 11, day, hour, 0, 0, Cst), true);

    private static ComingUpItem AllDay(ItemKind kind, string title, int day) =>
        new(kind, title, "", new DateTimeOffset(2026, 11, day, 0, 0, 0, Cst), false);

    [Fact]
    public void Compose_Empty() =>
        Assert.Empty(ComingUp.Compose(Array.Empty<ComingUpItem>(), Now, Tz));

    [Fact]
    public void Compose_Window90Days()
    {
        var rows = ComingUp.Compose(new[]
        {
            new ComingUpItem(ItemKind.School, "in", "", new DateTimeOffset(2027, 1, 31, 10, 0, 0, Cst), true),
            new ComingUpItem(ItemKind.School, "out", "", new DateTimeOffset(2027, 2, 1, 10, 0, 0, Cst), true),
            AllDay(ItemKind.Holiday, "yesterday", 1),
        }, Now, Tz);

        var row = Assert.Single(rows);
        Assert.Equal("in", row.Title);
        Assert.Equal("90d", row.Countdown);
    }

    [Fact]
    public void Compose_FarTest_DoesNotPushOutNearerItems()
    {
        var items = new List<ComingUpItem>();
        for (var d = 3; d <= 9; d++) items.Add(Timed(ItemKind.School, $"hw{d}", d));
        items.Add(Timed(ItemKind.Test, "far test", 25));

        var rows = ComingUp.Compose(items, Now, Tz);

        Assert.Equal(new[] { "hw3", "hw4", "hw5", "hw6", "hw7", "hw8" }, rows.Select(r => r.Title));
    }

    [Fact]
    public void Compose_FewItems_FillsFromLaterWeeks()
    {
        var rows = ComingUp.Compose(new[]
        {
            Timed(ItemKind.School, "soon", 5),
            Timed(ItemKind.School, "three weeks", 23),
            AllDay(ItemKind.Holiday, "Thanksgiving", 26),
        }, Now, Tz);

        Assert.Equal(new[] { "soon", "three weeks", "Thanksgiving" }, rows.Select(r => r.Title));
    }

    [Fact]
    public void Compose_DropsPastTimedItems_KeepsTodaysAllDayItems()
    {
        var rows = ComingUp.Compose(new[]
        {
            Timed(ItemKind.School, "past", 2, hour: 9),
            Timed(ItemKind.School, "later today", 2, hour: 23),
            AllDay(ItemKind.Holiday, "all day today", 2),
        }, Now, Tz);

        Assert.Equal(new[] { "all day today", "later today" }, rows.Select(r => r.Title));
    }

    [Fact]
    public void Compose_MapsRowFields()
    {
        var items = new[]
        {
            new ComingUpItem(ItemKind.Test, "Unit 3 Exam", "Test · BIOL", new DateTimeOffset(2026, 11, 3, 10, 0, 0, Cst), true),
            new ComingUpItem(ItemKind.Holiday, "Veterans Day", "Wed, Nov 11", new DateTimeOffset(2026, 11, 11, 0, 0, 0, Cst), false),
        };

        var rows = ComingUp.Compose(items, Now, Tz);

        Assert.Equal(new ComingUpRow("test", "Unit 3 Exam", "Test · BIOL", "1d", true), rows[0]);
        Assert.Equal(new ComingUpRow("holiday", "Veterans Day", "Wed, Nov 11", "9d", false), rows[1]);
    }

    [Fact]
    public void Compose_SortsByWhenThenKind()
    {
        var rows = ComingUp.Compose(new[]
        {
            Timed(ItemKind.Holiday, "holiday", 5),
            Timed(ItemKind.Birthday, "birthday", 5),
            Timed(ItemKind.School, "school", 5),
            Timed(ItemKind.Test, "test", 5),
            Timed(ItemKind.School, "earlier", 4),
        }, Now, Tz);

        Assert.Equal(new[] { "earlier", "test", "school", "birthday", "holiday" }, rows.Select(r => r.Title));
    }

    [Fact]
    public void Compose_TestsNeverCutOff()
    {
        var items = new List<ComingUpItem>();
        for (var d = 3; d <= 9; d++) items.Add(Timed(ItemKind.School, $"hw{d}", d));
        items.Add(Timed(ItemKind.Test, "late test", 15));
        Assert.Equal(8, items.Count);

        var rows = ComingUp.Compose(items, Now, Tz);

        Assert.Equal(6, rows.Count);
        Assert.Equal(new[] { "hw3", "hw4", "hw5", "hw6", "hw7", "late test" }, rows.Select(r => r.Title));
    }

    [Fact]
    public void Compose_MoreTestsThanMaxRows_KeepsEarliestTests()
    {
        var items = Enumerable.Range(3, 5).Select(d => Timed(ItemKind.Test, $"t{d}", d)).ToList();

        var rows = ComingUp.Compose(items, Now, Tz, maxRows: 3);

        Assert.Equal(new[] { "t3", "t4", "t5" }, rows.Select(r => r.Title));
    }

    [Fact]
    public void Compose_JustAfterMidnight_RecomputesCountdown()
    {
        var items = new[] { Timed(ItemKind.School, "hw", 3) };

        var before = ComingUp.Compose(items, new DateTimeOffset(2026, 11, 2, 23, 59, 0, Cst), Tz);
        var after = ComingUp.Compose(items, new DateTimeOffset(2026, 11, 3, 0, 1, 0, Cst), Tz);

        Assert.Equal("1d", Assert.Single(before).Countdown);
        Assert.Equal("today", Assert.Single(after).Countdown);
    }

    [Fact]
    public void Compose_WindowCrossesYearBoundary()
    {
        var now = new DateTimeOffset(2026, 12, 25, 9, 0, 0, Cst);
        var items = new[]
        {
            new ComingUpItem(ItemKind.Holiday, "in", "", new DateTimeOffset(2027, 3, 25, 0, 0, 0, Cst), false),
            new ComingUpItem(ItemKind.Holiday, "out", "", new DateTimeOffset(2027, 3, 26, 0, 0, 0, Cst), false),
        };

        var row = Assert.Single(ComingUp.Compose(items, now, Tz));

        Assert.Equal("in", row.Title);
        Assert.Equal("90d", row.Countdown);
    }
}
