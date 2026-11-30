using System.Security.Cryptography;
using System.Text;
using Sidedash.Core.Dates;
using Sidedash.Core.Storage;

namespace Sidedash.Core.Tests.Storage;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sidedash-test-" + Guid.NewGuid().ToString("N"));

    public TempDir() => Directory.CreateDirectory(Path);

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); } catch (IOException) { }
    }
}

public class ConfigStoreTests
{
    [Fact]
    public void ConfigStore_MissingFile_WritesDefaults()
    {
        using var dir = new TempDir();
        var data = Path.Combine(dir.Path, "data");

        var c = ConfigStore.Load(data);

        Assert.True(File.Exists(Path.Combine(data, "config.json")));
        Assert.Equal(40.7128, c.Latitude);
        Assert.Equal(-74.0060, c.Longitude);
        Assert.Equal("America/New_York", c.TimeZone);
        Assert.Equal("YOUR_MONITOR_EDID", c.MonitorName);
        Assert.Equal("", c.EarningsUrl);
        Assert.Equal("http://homeassistant.local:8123", c.HaBaseUrl);
        Assert.Equal(4, c.LightTargets.Count);
        Assert.Equal("light.pc_lighting", c.LightTargets[3].EntityId);
        Assert.Equal(5, c.Scenes.Count);
        Assert.Equal("scene.warm_evening", c.Scenes[1].EntityId);
        Assert.Equal(
            [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents")],
            c.RepoRoots);
        Assert.Equal(3, c.RepoDepth);
        Assert.Equal("", c.SunshadeOnHotkey);
        Assert.Equal("Ctrl+Alt+Shift+F11", c.SunshadeOffHotkey);
        Assert.Equal(25, c.FocusMinutes);
        Assert.Null(c.FocusScene);
        Assert.Equal(300, c.WeatherIntervalSec);
        Assert.Equal(60, c.EarningsIntervalSec);
        Assert.Equal(1800, c.CanvasIntervalSec);
        Assert.Equal(30, c.LightsIntervalSec);
        Assert.Equal(600, c.ReposIntervalSec);
        Assert.Equal(10, c.PcIntervalSec);
    }

    [Fact]
    public void ConfigStore_PartialJson_KeepsDefaults()
    {
        using var dir = new TempDir();
        File.WriteAllText(Path.Combine(dir.Path, "config.json"), """{ "repoDepth": 5, "focusMinutes": 50, "unknownField": true }""");

        var c = ConfigStore.Load(dir.Path);

        Assert.Equal(5, c.RepoDepth);
        Assert.Equal(50, c.FocusMinutes);
        Assert.Equal("YOUR_MONITOR_EDID", c.MonitorName);
        Assert.Equal(5, c.Scenes.Count);
        Assert.Equal(10, c.PcIntervalSec);
    }

    [Fact]
    public void ConfigStore_EmptyLightTargets_AndBadHaUrl_FallBackToDefaults()
    {
        using var dir = new TempDir();
        File.WriteAllText(Path.Combine(dir.Path, "config.json"), """{ "lightTargets": [], "haBaseUrl": "not a url" }""");

        var c = ConfigStore.Load(dir.Path);
        var d = new SidedashConfig();

        Assert.Equal(d.LightTargets.Count, c.LightTargets.Count);
        Assert.NotEmpty(c.LightTargets);
        Assert.Equal(d.HaBaseUrl, c.HaBaseUrl);
    }

    [Fact]
    public void ConfigStore_CorruptJson_BacksUpAndUsesDefaults()
    {
        using var dir = new TempDir();
        File.WriteAllText(Path.Combine(dir.Path, "config.json"), "{ not json");

        var c = ConfigStore.Load(dir.Path);

        Assert.Equal(25, c.FocusMinutes);
        Assert.True(File.Exists(Path.Combine(dir.Path, "config.json.bad")));
    }

    [Fact]
    public void ConfigStore_SaveThenLoad_RoundTrips()
    {
        using var dir = new TempDir();
        var c = ConfigStore.Load(dir.Path) with { FocusMinutes = 40, FocusScene = "scene.night" };
        ConfigStore.Save(dir.Path, c);

        var back = ConfigStore.Load(dir.Path);

        Assert.Equal(40, back.FocusMinutes);
        Assert.Equal("scene.night", back.FocusScene);
    }
}

public class SecretStoreTests
{
    [Fact]
    public void SecretStore_RoundTrip_UsesEntropy()
    {
        using var dir = new TempDir();
        var store = new SecretStore(dir.Path);

        store.Set("test", "hunter2");

        Assert.True(store.Has("test"));
        Assert.Equal("hunter2", store.Get("test"));
        var raw = File.ReadAllBytes(Path.Combine(dir.Path, "secrets", "test.bin"));
        var plain = ProtectedData.Unprotect(raw, Encoding.UTF8.GetBytes("Sidedash.v1.test"), DataProtectionScope.CurrentUser);
        Assert.Equal("hunter2", Encoding.UTF8.GetString(plain));
    }

    [Fact]
    public void SecretStore_Missing_ReturnsNull()
    {
        using var dir = new TempDir();
        var store = new SecretStore(dir.Path);

        Assert.Null(store.Get("nope"));
        Assert.False(store.Has("nope"));
    }
}

public class DatesStoreTests
{
    [Fact]
    public void DatesStore_RoundTrip()
    {
        using var dir = new TempDir();
        var entries = new[]
        {
            new DateEntry("a", "Sam", 3, 14, 1990, DateEntryKind.Birthday),
            new DateEntry("b", "Trip", 12, 1, null, DateEntryKind.Custom),
        };

        DatesStore.Save(dir.Path, entries);
        var back = DatesStore.Load(dir.Path);

        Assert.Equal(entries, back);
    }

    [Fact]
    public void DatesStore_MissingFile_ReturnsEmpty()
    {
        using var dir = new TempDir();
        Assert.Empty(DatesStore.Load(dir.Path));
    }
}

public class AtomicFileTests
{
    [Fact]
    public void WriteAllText_ReplacesAndLeavesNoTemp()
    {
        using var dir = new TempDir();
        var p = Path.Combine(dir.Path, "x.txt");

        AtomicFile.WriteAllText(p, "one");
        AtomicFile.WriteAllText(p, "two");

        Assert.Equal("two", File.ReadAllText(p));
        Assert.False(File.Exists(p + ".tmp"));
    }
}

public class DoneStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 8, 14, 0, 0, TimeSpan.FromHours(-6));

    [Fact]
    public void Missing_IsEmpty()
    {
        using var dir = new TempDir();
        Assert.Empty(DoneStore.Ids(dir.Path));
    }

    [Fact]
    public void Add_PersistsAndDedupes()
    {
        using var dir = new TempDir();
        DoneStore.Add(dir.Path, "event-assignment-1", Now);
        DoneStore.Add(dir.Path, "event-assignment-2", Now);
        DoneStore.Add(dir.Path, "event-assignment-1", Now.AddMinutes(1));
        Assert.Equal(new HashSet<string> { "event-assignment-1", "event-assignment-2" }, DoneStore.Ids(dir.Path));
        Assert.Equal(2, DoneStore.Load(dir.Path).Count);
    }

    [Fact]
    public void Add_PrunesOldEntries()
    {
        using var dir = new TempDir();
        DoneStore.Add(dir.Path, "old", Now - DoneStore.Keep - TimeSpan.FromDays(1));
        DoneStore.Add(dir.Path, "new", Now);
        Assert.Equal(new HashSet<string> { "new" }, DoneStore.Ids(dir.Path));
    }

    [Fact]
    public void Corrupt_IsMovedAside()
    {
        using var dir = new TempDir();
        File.WriteAllText(System.IO.Path.Combine(dir.Path, "done.json"), "{nope");
        Assert.Empty(DoneStore.Ids(dir.Path));
        Assert.True(File.Exists(System.IO.Path.Combine(dir.Path, "done.json.bad")));
    }
}
