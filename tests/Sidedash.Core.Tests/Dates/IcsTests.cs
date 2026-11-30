using Sidedash.Core.Dates;

namespace Sidedash.Core.Tests.Dates;

public class IcsTests
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    private static string Wrap(params string[] eventLines) =>
        string.Join("\r\n", new[] { "BEGIN:VCALENDAR", "VERSION:2.0", "BEGIN:VEVENT" }
            .Concat(eventLines)
            .Concat(new[] { "END:VEVENT", "END:VCALENDAR", "" }));

    [Fact]
    public void Parse_UnfoldsAndUnescapes()
    {
        var ics = Wrap(
            "UID:event-assignment-1",
            "DTSTART:20261106T055900Z",
            "SUMMARY:Read chapters 1\\, 2\\; and 3\\nthen a back\\\\slash with a very long ti",
            " tle that was folded",
            "URL;VALUE=URI:https://canvas.example.edu/calendar?event_id=1");

        var events = Ics.Parse(ics, Tz);

        var e = Assert.Single(events);
        Assert.Equal("event-assignment-1", e.Uid);
        Assert.Equal("Read chapters 1, 2; and 3\nthen a back\\slash with a very long title that was folded", e.Summary);
        Assert.Equal("https://canvas.example.edu/calendar?event_id=1", e.Url);
    }

    [Fact]
    public void Parse_UtcDueDate_ShowsCentralDayAndTime()
    {
        var ics = Wrap("UID:event-assignment-2", "DTSTART:20261106T055900Z", "SUMMARY:Essay");

        var e = Assert.Single(Ics.Parse(ics, Tz));

        var local = TimeZoneInfo.ConvertTime(e.Start, Tz);
        Assert.Equal(new DateTime(2026, 11, 5, 23, 59, 0), local.DateTime);
        Assert.False(e.AllDay);
    }

    [Fact]
    public void Parse_AcrossDstEnd_UsesCorrectOffset()
    {
        var ics = string.Join("\r\n", new[]
        {
            "BEGIN:VCALENDAR",
            "BEGIN:VEVENT", "UID:a", "DTSTART:20261101T075900Z", "SUMMARY:After", "END:VEVENT",
            "BEGIN:VEVENT", "UID:b", "DTSTART:20261031T045900Z", "SUMMARY:Before", "END:VEVENT",
            "END:VCALENDAR", "",
        });

        var events = Ics.Parse(ics, Tz);

        var after = TimeZoneInfo.ConvertTime(events.Single(x => x.Uid == "a").Start, Tz);
        Assert.Equal(new DateTime(2026, 11, 1, 1, 59, 0), after.DateTime);
        Assert.Equal(TimeSpan.FromHours(-6), after.Offset);

        var before = TimeZoneInfo.ConvertTime(events.Single(x => x.Uid == "b").Start, Tz);
        Assert.Equal(new DateTime(2026, 10, 30, 23, 59, 0), before.DateTime);
        Assert.Equal(TimeSpan.FromHours(-5), before.Offset);
    }

    [Fact]
    public void Parse_AllDay()
    {
        var ics = Wrap("UID:event-assignment-3", "DTSTART;VALUE=DATE:20261105", "SUMMARY:Lab report");

        var e = Assert.Single(Ics.Parse(ics, Tz));

        Assert.True(e.AllDay);
        Assert.Equal(new DateTime(2026, 11, 5, 0, 0, 0), TimeZoneInfo.ConvertTime(e.Start, Tz).DateTime);
        Assert.Equal(TimeSpan.FromHours(-6), e.Start.Offset);
    }

    [Fact]
    public void Parse_TzidLocalTime_UsesThatZone()
    {
        var ics = Wrap("UID:c", "DTSTART;TZID=America/Chicago:20261109T100000", "SUMMARY:Quiz");

        var e = Assert.Single(Ics.Parse(ics, Tz));

        Assert.Equal(new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.FromHours(-6)), e.Start);
    }

    [Fact]
    public void Parse_UnknownTzid_FallsBackToDefaultZone()
    {
        var ics = Wrap("UID:d", "DTSTART;TZID=Not/AZone:20261109T100000", "SUMMARY:Quiz");

        var e = Assert.Single(Ics.Parse(ics, Tz));

        Assert.Equal(new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.FromHours(-6)), e.Start);
    }

    [Fact]
    public void Parse_SkipsEventsWithoutDtstart_AndIgnoresVtimezone()
    {
        var ics = string.Join("\r\n", new[]
        {
            "BEGIN:VCALENDAR",
            "BEGIN:VTIMEZONE", "TZID:America/Chicago", "BEGIN:STANDARD", "DTSTART:20071104T020000", "END:STANDARD", "END:VTIMEZONE",
            "BEGIN:VEVENT", "UID:nostart", "SUMMARY:No start", "END:VEVENT",
            "BEGIN:VEVENT", "UID:ok", "DTSTART:20261106T055900Z", "DTEND:20261107T055900Z", "SUMMARY:Fine", "END:VEVENT",
            "END:VCALENDAR", "",
        });

        var e = Assert.Single(Ics.Parse(ics, Tz));

        Assert.Equal("ok", e.Uid);
        Assert.Null(e.Url);
    }

    [Fact]
    public void Parse_LfOnlyLineEndings()
    {
        var ics = "BEGIN:VCALENDAR\nBEGIN:VEVENT\nUID:x\nDTSTART:20261106T055900Z\nSUMMARY:Hi\n there\nEND:VEVENT\nEND:VCALENDAR\n";

        var e = Assert.Single(Ics.Parse(ics, Tz));

        Assert.Equal("Hithere", e.Summary);
    }
}
