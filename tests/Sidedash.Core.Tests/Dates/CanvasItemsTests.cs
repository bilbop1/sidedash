using Sidedash.Core.Dates;

namespace Sidedash.Core.Tests.Dates;

public class CanvasItemsTests
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    private static IcsEvent Ev(string uid, string summary, DateTimeOffset start, bool allDay = false) =>
        new(uid, summary, start, allDay, null);

    private static readonly DateTimeOffset Nov5At2359 = new(2026, 11, 5, 23, 59, 0, TimeSpan.FromHours(-6));

    [Fact]
    public void From_KeepsAssignmentsAndTests_DropsClassMeetings()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "canvas-sample.ics");
        var events = Ics.Parse(File.ReadAllText(path), Tz);

        var items = CanvasItems.From(events, Tz);

        Assert.Equal(6, events.Count);
        Assert.Equal(4, items.Count);
        Assert.Contains(items, i => i.Title == "Essay draft" && i.Kind == ItemKind.School);
        Assert.Contains(items, i => i.Title == "Lab report 4" && i.Kind == ItemKind.School);
        Assert.Contains(items, i => i.Title == "Unit 3 Exam" && i.Kind == ItemKind.Test);
        Assert.Contains(items, i => i.Title == "Ch. 7–8 Quiz" && i.Kind == ItemKind.Test);
        Assert.DoesNotContain(items, i => i.Title is "Lecture" or "Office hours");
    }

    [Fact]
    public void From_TestPrefixAndCourse()
    {
        var start = new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.FromHours(-6));
        var items = CanvasItems.From(
            new[] { Ev("event-calendar-event-1", "Ch. 7–8 Quiz [BIOL 1108-02 Fall 2026]", start) }, Tz);

        var item = Assert.Single(items);
        Assert.Equal(ItemKind.Test, item.Kind);
        Assert.Equal("Ch. 7–8 Quiz", item.Title);
        Assert.StartsWith("Test · BIOL 1108 · ", item.Meta);
        Assert.Equal("Test · BIOL 1108 · 10:00 am", item.Meta);
        Assert.True(item.HasTime);
        Assert.Equal(start, item.When);
    }

    [Fact]
    public void From_AssignmentMeta_CourseAndLowercaseTime()
    {
        var items = CanvasItems.From(
            new[] { Ev("event-assignment-1", "Essay draft [ENGL 1102-01 Fall 2026]", Nov5At2359) }, Tz);

        var item = Assert.Single(items);
        Assert.Equal(ItemKind.School, item.Kind);
        Assert.Equal("Essay draft", item.Title);
        Assert.Equal("ENGL 1102 · 11:59 pm", item.Meta);
    }

    [Fact]
    public void From_AllDay_OmitsTime()
    {
        var day = new DateTimeOffset(2026, 11, 5, 0, 0, 0, TimeSpan.FromHours(-6));
        var items = CanvasItems.From(
            new[]
            {
                Ev("event-assignment-1", "Lab report [BIOL 1108-02 Fall 2026]", day, allDay: true),
                Ev("event-assignment-2", "Final exam [MATH 1550-03 Fall 2026]", day, allDay: true),
            }, Tz);

        Assert.False(items[0].HasTime);
        Assert.Equal("BIOL 1108", items[0].Meta);
        Assert.Equal("Test · MATH 1550", items[1].Meta);
    }

    [Fact]
    public void From_MissingCourse_OmitsThatPart()
    {
        var items = CanvasItems.From(
            new[]
            {
                Ev("event-assignment-1", "Reading response", Nov5At2359),
                Ev("event-assignment-2", "Midterm", Nov5At2359),
            }, Tz);

        Assert.Equal("11:59 pm", items[0].Meta);
        Assert.Equal("Reading response", items[0].Title);
        Assert.Equal("Test · 11:59 pm", items[1].Meta);
    }

    [Theory]
    [InlineData("Quiz 3", true)]
    [InlineData("Weekly quizzes", true)]
    [InlineData("Unit tests review", true)]
    [InlineData("Final", true)]
    [InlineData("Finals week", true)]
    [InlineData("MIDTERM", true)]
    [InlineData("Exams", true)]
    [InlineData("Protest paper", false)]
    [InlineData("Latest news", false)]
    [InlineData("Finalize outline", false)]
    [InlineData("Contest entry", false)]
    public void From_TestRegex(string title, bool isTest)
    {
        var items = CanvasItems.From(new[] { Ev("event-assignment-9", title, Nov5At2359) }, Tz);

        Assert.Equal(isTest ? ItemKind.Test : ItemKind.School, Assert.Single(items).Kind);
    }

    [Fact]
    public void From_CalendarEventThatIsNotATest_IsDropped()
    {
        var items = CanvasItems.From(
            new[] { Ev("event-calendar-event-5", "Lecture [ENGL 1102-01 Fall 2026]", Nov5At2359) }, Tz);

        Assert.Empty(items);
    }

    [Theory]
    [InlineData("Ch6 Required Exercises [Fall 2026 ACCT3400-1]", "Ch6 Required Exercises", "ACCT 3400")]
    [InlineData("DAY 1: Individual Assignment: Create an Email ... [Fall 2026 MRKT3730-1]",
        "DAY 1: Individual Assignment: Create an Email ...", "MRKT 3730")]
    [InlineData("Paper 2 [Fall 2026 MGMT4350-1]", "Paper 2", "MGMT 4350")]
    [InlineData("Essay draft [Fall 2026 ENGL 1102-01]", "Essay draft", "ENGL 1102")]
    [InlineData("Essay draft [ENGL 1102-01 Fall 2026]", "Essay draft", "ENGL 1102")]
    public void From_ReadsCourseFromBracket(string summary, string title, string course)
    {
        var item = Assert.Single(CanvasItems.From(new[] { Ev("event-assignment-7", summary, Nov5At2359) }, Tz));

        Assert.Equal(title, item.Title);
        Assert.Equal($"{course} · 11:59 pm", item.Meta);
    }

    [Fact]
    public void From_BracketWithoutCourseCode_OmitsCourse()
    {
        var item = Assert.Single(CanvasItems.From(
            new[] { Ev("event-assignment-8", "Reading response [Fall 2026]", Nov5At2359) }, Tz));

        Assert.Equal("Reading response", item.Title);
        Assert.Equal("11:59 pm", item.Meta);
    }

    [Fact]
    public void From_RealFeedDuplicatedValueParam_IsAllDay()
    {
        var ics = string.Join("\r\n",
            "BEGIN:VCALENDAR", "BEGIN:VEVENT",
            "UID:event-assignment-9001",
            "DTSTART;VALUE=DATE;VALUE=DATE:20261012",
            "DTEND;VALUE=DATE;VALUE=DATE:20261012",
            "SUMMARY:Ch6 Required Exercises [Fall 2026 ACCT3400-1]",
            "END:VEVENT", "END:VCALENDAR", "");

        var events = Ics.Parse(ics, Tz);
        var e = Assert.Single(events);
        var item = Assert.Single(CanvasItems.From(events, Tz));

        Assert.True(e.AllDay);
        Assert.Equal(new DateTime(2026, 10, 12), TimeZoneInfo.ConvertTime(e.Start, Tz).DateTime);
        Assert.False(item.HasTime);
        Assert.Equal("ACCT 3400", item.Meta);
    }

    [Fact]
    public void From_CarriesUidAsId()
    {
        var items = CanvasItems.From(
            new[] { Ev("event-assignment-42", "Essay draft [ENGL 1102-01 Fall 2026]", Nov5At2359) }, Tz);
        Assert.Equal("event-assignment-42", Assert.Single(items).Id);
    }
}
