namespace Sidedash.Core.Earnings;

public sealed record EarningsDay(DateOnly Date, decimal? Amount, bool Partial, bool IsToday);

public sealed record EarningsCard(
    decimal? Today,
    decimal ReadyToPayOut,
    int Checked,
    int Enabled,
    DateTimeOffset? CheckedAt,
    IReadOnlyList<EarningsDay> Last7,
    bool SourceOnline = true,
    bool BridgeStale = false,
    int? BridgeAgeSec = null,
    string? BridgeAgeText = null,
    string? BridgeError = null);
