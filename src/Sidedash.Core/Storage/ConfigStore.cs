using System.Text.Json;

namespace Sidedash.Core.Storage;

public static class ConfigStore
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private const string FileName = "config.json";

    /// <summary>
    /// Loads <c>config.json</c>. Missing file: writes and returns the defaults. Missing fields fall back to defaults.
    /// Unreadable JSON is moved aside to <c>config.json.bad</c> and defaults are used.
    /// </summary>
    public static SidedashConfig Load(string dataDir)
    {
        var path = Path.Combine(dataDir, FileName);
        if (!File.Exists(path))
        {
            var defaults = new SidedashConfig();
            Save(dataDir, defaults);
            return defaults;
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<SidedashConfig>(File.ReadAllText(path), Json);
            if (loaded is not null) return Normalize(loaded);
        }
        catch (JsonException) { }

        File.Move(path, path + ".bad", overwrite: true);
        return new SidedashConfig();
    }

    public static void Save(string dataDir, SidedashConfig c)
    {
        Directory.CreateDirectory(dataDir);
        AtomicFile.WriteAllText(Path.Combine(dataDir, FileName), JsonSerializer.Serialize(c, Json));
    }

    // Explicit JSON nulls would otherwise overwrite non-nullable defaults.
    private static SidedashConfig Normalize(SidedashConfig c)
    {
        var d = new SidedashConfig();
        return c with
        {
            TimeZone = c.TimeZone ?? d.TimeZone,
            MonitorName = c.MonitorName ?? d.MonitorName,
            EarningsUrl = c.EarningsUrl ?? d.EarningsUrl,
            HaBaseUrl = IsHttpUrl(c.HaBaseUrl) ? c.HaBaseUrl : d.HaBaseUrl,
            LightTargets = c.LightTargets is { Count: > 0 } ? c.LightTargets : d.LightTargets,
            Scenes = c.Scenes ?? d.Scenes,
            RepoRoots = c.RepoRoots ?? d.RepoRoots,
            SunshadeOnHotkey = c.SunshadeOnHotkey ?? d.SunshadeOnHotkey,
            SunshadeOffHotkey = c.SunshadeOffHotkey ?? d.SunshadeOffHotkey,
        };
    }

    public static bool IsHttpUrl(string? s) =>
        Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme is "http" or "https";
}
