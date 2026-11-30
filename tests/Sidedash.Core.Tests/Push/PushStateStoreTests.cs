using Sidedash.Core.Push;

namespace Sidedash.Core.Tests.Push;

public class PushStateStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sidedash-push-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void Missing_IsNull() => Assert.Null(PushStateStore.LastSent(_dir));

    [Fact]
    public void RoundTrips()
    {
        PushStateStore.Save(_dir, new DateOnly(2026, 11, 18));
        Assert.Equal(new DateOnly(2026, 11, 18), PushStateStore.LastSent(_dir));
        Assert.Contains("2026-11-18", File.ReadAllText(Path.Combine(_dir, "push-state.json")));
    }

    [Fact]
    public void Corrupt_IsNull()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "push-state.json"), "{nope");
        Assert.Null(PushStateStore.LastSent(_dir));
    }
}
