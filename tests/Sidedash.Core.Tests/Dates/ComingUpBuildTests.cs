using Sidedash.Core.Dates;

namespace Sidedash.Core.Tests.Dates;

/// <summary>The card is composed on every post from cached data, so outages and midnight never freeze it.</summary>
public class ComingUpBuildTests
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly TimeSpan Cst = TimeSpan.FromHours(-6);
    private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(1);
    private static readonly DateTimeOffset Evening = new(2026, 11, 2, 21, 41, 0, Cst);
    private static readonly DateTimeOffset JustAfterMidnight = new(2026, 11, 3, 0, 5, 0, Cst);

    private static ComingUpItem Due(string title, int day) =>
        new(ItemKind.School, title, "ENGL 1102 · 11:59 pm", new DateTimeOffset(2026, 11, day, 23, 59, 0, Cst), true);

    [Fact]
    public void Build_AfterMidnightWithCanvasDown_CountdownsAreRecomputed()
    {
        var feed = new SchoolFeed([Due("Essay", 4)], Evening, Configured: true); // last good download: yesterday evening
        var dates = new[] { new DateEntry("1", "Sam", 11, 4, 2000, DateEntryKind.Birthday) };

        var before = ComingUp.Build(feed, dates, Evening, Tz, StaleAfter);
        var after = ComingUp.Build(feed, dates, JustAfterMidnight, Tz, StaleAfter);

        Assert.Equal("2d", before.Rows.First(r => r.Title == "Essay").Countdown);
        Assert.Equal("1d", after.Rows.First(r => r.Title == "Essay").Countdown);
        Assert.True(after.Rows.First(r => r.Title == "Essay").Soon);
        Assert.Equal("1d", after.Rows.First(r => r.Kind == "birthday").Countdown);
    }

    [Fact]
    public void Build_CanvasNeverLoaded_StillShowsHolidaysAndDates()
    {
        var feed = new SchoolFeed([], null, Configured: true);
        var dates = new[] { new DateEntry("1", "Sam", 11, 4, null, DateEntryKind.Birthday) };

        var card = ComingUp.Build(feed, dates, JustAfterMidnight, Tz, StaleAfter);

        Assert.Contains(card.Rows, r => r.Kind == "holiday"); // Election Day / Veterans Day are inside the window
        Assert.Contains(card.Rows, r => r.Kind == "birthday");
        Assert.Equal("Canvas not loaded yet", card.CanvasText);
        Assert.Null(card.CanvasAt);
    }

    [Fact]
    public void Build_StaleCanvasFeed_SaysHowOld()
    {
        var feed = new SchoolFeed([Due("Essay", 4)], JustAfterMidnight.AddHours(-2), Configured: true);

        var card = ComingUp.Build(feed, [], JustAfterMidnight, Tz, StaleAfter);

        Assert.Equal("Canvas updated 2h ago", card.CanvasText);
        Assert.Equal(JustAfterMidnight.AddHours(-2), card.CanvasAt);
    }

    [Fact]
    public void Build_FreshOrUnconfiguredCanvas_HasNoCanvasText()
    {
        var fresh = new SchoolFeed([], JustAfterMidnight.AddMinutes(-10), Configured: true);

        Assert.Null(ComingUp.Build(fresh, [], JustAfterMidnight, Tz, StaleAfter).CanvasText);
        Assert.Null(ComingUp.Build(SchoolFeed.Empty, [], JustAfterMidnight, Tz, StaleAfter).CanvasText);
    }

    [Fact]
    public void Build_CheckedOffSchoolItems_AreHidden()
    {
        var a = Due("Essay", 4) with { Id = "event-assignment-1" };
        var b = Due("Lab", 5) with { Id = "event-assignment-2" };
        var feed = new SchoolFeed([a, b], Evening, Configured: true);

        var card = ComingUp.Build(feed, [], Evening, Tz, StaleAfter, new HashSet<string> { "event-assignment-1" });

        Assert.DoesNotContain(card.Rows, r => r.Title == "Essay");
        var lab = Assert.Single(card.Rows, r => r.Title == "Lab");
        Assert.Equal("event-assignment-2", lab.Id);
    }

    [Fact]
    public void Build_NonSchoolRows_HaveNoId()
    {
        var dates = new[] { new DateEntry("1", "Sam", 11, 4, null, DateEntryKind.Birthday) };
        var card = ComingUp.Build(SchoolFeed.Empty, dates, Evening, Tz, StaleAfter, new HashSet<string>());
        Assert.All(card.Rows, r => Assert.Null(r.Id));
    }
}
