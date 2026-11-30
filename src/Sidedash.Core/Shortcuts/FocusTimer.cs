namespace Sidedash.Core.Shortcuts;

public sealed class FocusTimer
{
    public DateTimeOffset? EndsAt { get; private set; }

    /// <summary>Starts a countdown of <paramref name="length"/> when idle; cancels it when running.</summary>
    public void Toggle(DateTimeOffset now, TimeSpan length) => EndsAt = EndsAt is null ? now + length : null;

    /// <summary>True exactly once, when the countdown has reached its end; then the timer goes idle.</summary>
    public bool CheckEnded(DateTimeOffset now)
    {
        if (EndsAt is not { } ends || now < ends) return false;
        EndsAt = null;
        return true;
    }
}