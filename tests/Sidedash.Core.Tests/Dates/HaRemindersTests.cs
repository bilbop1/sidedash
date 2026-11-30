using Sidedash.Core.Dates;

namespace Sidedash.Core.Tests.Dates;

public class HaRemindersTests
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    private static string Response(string items) =>
        "{\"changed_states\":[],\"service_response\":{\"todo.reminders\":{\"items\":[" + items + "]}}}";

    [Fact]
    public void Parse_DatetimeWithOffset_IsTimedReminderInChicago()
    {
        var json = Response("{\"summary\":\"Movie quote requirements assignment\",\"uid\":\"a1\",\"status\":\"needs_action\",\"due\":\"2026-11-20T23:00:00+00:00\"}");

        var items = HaReminders.Parse(json, Tz)!;

        var i = Assert.Single(items);
        Assert.Equal(ItemKind.Reminder, i.Kind);
        Assert.Equal("Movie quote requirements assignment", i.Title);
        Assert.True(i.HasTime);
        Assert.Equal(new DateTimeOffset(2026, 11, 20, 17, 0, 0, TimeSpan.FromHours(-6)), i.When);
        Assert.Equal(TimeSpan.FromHours(-6), i.When.Offset); // shown in Chicago time
        Assert.Equal("5:00 pm", i.Meta);
        Assert.Null(i.Id); // reminders are completed in HA, never checked off on the dash
    }

    [Fact]
    public void Parse_DatetimeWithChicagoOffset()
    {
        var json = Response("{\"summary\":\"Skin sale\",\"due\":\"2026-11-25T12:00:00-06:00\"}");
        var i = Assert.Single(HaReminders.Parse(json, Tz)!);
        Assert.Equal(new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.FromHours(-6)), i.When);
        Assert.Equal("12:00 pm", i.Meta);
    }

    [Fact]
    public void Parse_DateOnly_IsAllDayAtLocalMidnight()
    {
        var json = Response("{\"summary\":\"Renew tags\",\"uid\":\"b\",\"status\":\"needs_action\",\"due\":\"2026-11-25\",\"description\":\"x\"}");

        var i = Assert.Single(HaReminders.Parse(json, Tz)!);

        Assert.False(i.HasTime);
        Assert.Equal(new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.FromHours(-6)), i.When);
        Assert.Equal("Wed, Nov 25", i.Meta);
    }

    [Fact]
    public void Parse_DatetimeWithoutOffset_IsTreatedAsLocal()
    {
        var json = Response("{\"summary\":\"Call\",\"due\":\"2026-11-25T12:00:00\"}");
        var i = Assert.Single(HaReminders.Parse(json, Tz)!);
        Assert.Equal(new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.FromHours(-6)), i.When);
    }

    [Fact]
    public void Parse_MissingOrBadDue_BlankSummary_AndCompleted_AreSkipped()
    {
        var json = Response(
            "{\"summary\":\"No due\",\"uid\":\"c\",\"status\":\"needs_action\"}," +
            "{\"summary\":\"Null due\",\"due\":null}," +
            "{\"summary\":\"Garbage due\",\"due\":\"soon\"}," +
            "{\"summary\":\"  \",\"due\":\"2026-11-25\"}," +
            "{\"summary\":\"Done one\",\"status\":\"completed\",\"due\":\"2026-11-25\"}," +
            "\"not an object\"," +
            "{\"summary\":\"Kept\",\"due\":\"2026-11-26\"}");

        var items = HaReminders.Parse(json, Tz)!;

        Assert.Equal(["Kept"], items.Select(i => i.Title));
    }

    [Fact]
    public void Parse_EmptyList_IsEmptyNotNull()
    {
        Assert.Empty(HaReminders.Parse(Response(""), Tz)!);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"changed_states\":[]}")]
    [InlineData("{\"service_response\":{\"todo.other\":{\"items\":[]}}}")]
    [InlineData("{\"service_response\":{\"todo.reminders\":{\"items\":{}}}}")]
    [InlineData("{\"service_response\":{\"todo.reminders\":{\"items\":[")]
    public void Parse_Malformed_ReturnsNull(string json)
    {
        Assert.Null(HaReminders.Parse(json, Tz));
    }

    [Fact]
    public void Command_PostsGetItemsWithReturnResponse()
    {
        var (path, body) = HaReminders.Command;
        Assert.Equal("/api/services/todo/get_items?return_response", path);
        Assert.Equal("{\"entity_id\":\"todo.reminders\",\"status\":\"needs_action\"}", body);
    }
}
