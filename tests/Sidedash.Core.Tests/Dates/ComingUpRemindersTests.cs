using Sidedash.Core.Dates;

namespace Sidedash.Core.Tests.Dates;

public class ComingUpRemindersTests
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly TimeSpan Cst = TimeSpan.FromHours(-6);
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 9, 0, 0, Cst);

    private static ComingUpItem Reminder(string title, int day, int hour) =>
        new(ItemKind.Reminder, title, "x", new DateTimeOffset(2026, 11, day, hour, 0, 0, Cst), true);

    [Fact]
    public void Build_MergesReminders_AsReminderRows()
    {
        var feed = new SchoolFeed([], Now, Configured: true);
        var card = ComingUp.Build(feed, [], Now, Tz, TimeSpan.FromHours(1), reminders: [Reminder("Movie quote", 20, 17)]);

        var row = Assert.Single(card.Rows, r => r.Title == "Movie quote");
        Assert.Equal("reminder", row.Kind);
        Assert.Null(row.Id);
    }

    [Fact]
    public void Build_RemindersIgnoreDoneList()
    {
        var withId = Reminder("Has id", 20, 17) with { Id = "u1" };
        var card = ComingUp.Build(new SchoolFeed([], Now, true), [], Now, Tz, TimeSpan.FromHours(1),
            done: new HashSet<string> { "u1" }, reminders: [withId]);
        Assert.Contains(card.Rows, r => r.Title == "Has id");
    }

    [Fact]
    public void Compose_ReminderSortsWithSchool_AfterTestsBeforeBirthdays()
    {
        var at = new DateTimeOffset(2026, 11, 20, 17, 0, 0, Cst);
        var midnight = new DateTimeOffset(2026, 11, 21, 0, 0, 0, Cst);
        var items = new[]
        {
            new ComingUpItem(ItemKind.Birthday, "bday", "", midnight, false),
            new ComingUpItem(ItemKind.Holiday, "hol", "", midnight, false),
            new ComingUpItem(ItemKind.Reminder, "rem", "", midnight, false),
            new ComingUpItem(ItemKind.Reminder, "rem timed", "", at, true),
            new ComingUpItem(ItemKind.Test, "test", "", at, true),
        };

        var rows = ComingUp.Compose(items, Now, Tz);

        Assert.Equal(["test", "rem timed", "rem", "bday", "hol"], rows.Select(r => r.Title));
    }

    [Fact]
    public void Items_IsTheFullMergedListWithoutTheRowCap()
    {
        var school = Enumerable.Range(0, 10)
            .Select(i => new ComingUpItem(ItemKind.School, $"hw{i}", "", Now.AddHours(1 + i), true, $"id{i}"))
            .ToList();
        var feed = new SchoolFeed(school, Now, true);

        var all = ComingUp.Items(feed, [], Now, Tz, done: new HashSet<string> { "id3" }, reminders: [Reminder("r", 18, 23)]);

        Assert.Equal(9, all.Count(i => i.Kind == ItemKind.School));
        Assert.DoesNotContain(all, i => i.Title == "hw3");
        Assert.Contains(all, i => i.Kind == ItemKind.Reminder);
        Assert.Contains(all, i => i.Title == "Thanksgiving");
    }
}
