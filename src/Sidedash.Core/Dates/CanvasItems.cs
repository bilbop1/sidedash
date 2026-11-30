using System.Globalization;
using System.Text.RegularExpressions;

namespace Sidedash.Core.Dates;

/// <summary>Turns Canvas calendar feed events into school items: assignments and tests only.</summary>
public static partial class CanvasItems
{
    private const string AssignmentPrefix = "event-assignment-";

    [GeneratedRegex(@"\b(quiz|test|exam|midterm|final)(s|zes)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TestPattern();

    [GeneratedRegex(@"\s*\[([^\[\]]*)\]\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingBracket();

    [GeneratedRegex(@"^([A-Z]{2,5})\s*(\d{3,4})(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex CourseCode();

    public static IReadOnlyList<ComingUpItem> From(IEnumerable<IcsEvent> events, TimeZoneInfo tz)
    {
        var items = new List<ComingUpItem>();

        foreach (var e in events)
        {
            var (title, course) = SplitSummary(e.Summary);
            var isTest = TestPattern().IsMatch(title);
            var isAssignment = e.Uid.StartsWith(AssignmentPrefix, StringComparison.Ordinal);
            if (!isTest && !isAssignment) continue;

            var parts = new List<string>(3);
            if (isTest) parts.Add("Test");
            if (course.Length > 0) parts.Add(course);
            if (!e.AllDay)
            {
                var local = TimeZoneInfo.ConvertTime(e.Start, tz);
                parts.Add(local.ToString("h:mm tt", CultureInfo.InvariantCulture).ToLowerInvariant());
            }

            items.Add(new ComingUpItem(
                isTest ? ItemKind.Test : ItemKind.School,
                title,
                string.Join(" · ", parts),
                e.Start,
                !e.AllDay,
                e.Uid));
        }

        return items;
    }

    private static (string Title, string Course) SplitSummary(string summary)
    {
        var trimmed = summary.Trim();
        var m = TrailingBracket().Match(trimmed);
        if (!m.Success) return (trimmed, "");

        var title = trimmed[..m.Index].Trim();
        if (title.Length == 0) title = trimmed;

        // The course is the first token shaped like MGMT4350-1 or ENGL 1102-01; "Fall 2026" is not one.
        var tokens = m.Groups[1].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < tokens.Length; i++)
        {
            var c = CourseCode().Match(tokens[i]);
            if (!c.Success && i + 1 < tokens.Length) c = CourseCode().Match($"{tokens[i]} {tokens[i + 1]}");
            if (c.Success) return (title, $"{c.Groups[1].Value} {c.Groups[2].Value}");
        }

        return (title, "");
    }
}
