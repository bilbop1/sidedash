namespace Sidedash.Core.Dates;

public enum DateEntryKind { Birthday, Custom }

/// <summary>
/// A user-entered date. A <see cref="DateEntryKind.Custom"/> entry with a <paramref name="Year"/> is a one-off;
/// without one it repeats yearly. For birthdays the year is the birth year.
/// </summary>
public sealed record DateEntry(string Id, string Name, int Month, int Day, int? Year, DateEntryKind Kind);
