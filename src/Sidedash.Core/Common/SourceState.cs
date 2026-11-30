namespace Sidedash.Core.Common;

public sealed class SourceState<T>
{
    private static readonly TimeSpan BaseBackoff = TimeSpan.FromSeconds(30);

    public T? LastGood { get; private set; }
    public DateTimeOffset? LastSuccess { get; private set; }
    public int Failures { get; private set; }

    public void Succeed(T value, DateTimeOffset now)
    {
        LastGood = value;
        LastSuccess = now;
        Failures = 0;
    }

    public void Fail() => Failures++;

    public TimeSpan NextDelay(TimeSpan interval)
    {
        if (Failures == 0) return interval;
        // Cap the exponent so a long outage cannot overflow the TimeSpan.
        var backoff = BaseBackoff * Math.Pow(2, Math.Min(Failures - 1, 20));
        return backoff < interval ? backoff : interval;
    }

    public bool IsStale(DateTimeOffset now, TimeSpan interval) =>
        LastSuccess is not { } last || now - last > interval * 2;
}
