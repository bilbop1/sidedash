using System.Text.Json;

namespace Sidedash.Core.Storage;

/// <summary>A school item checked off on the dash: its Canvas UID and when.</summary>
public sealed record DoneEntry(string Id, DateTimeOffset DoneAt);

/// <summary>
/// <c>done.json</c>: Canvas items the user checked off on the dash. The calendar feed never says what was submitted, so
/// this list is what hides them. Entries older than <see cref="Keep"/> are dropped on the next write; by then the
/// item has long left the 14-day window.
/// </summary>
public static class DoneStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private const string FileName = "done.json";

    public static readonly TimeSpan Keep = TimeSpan.FromDays(120);

    public static List<DoneEntry> Load(string dataDir)
    {
        var path = Path.Combine(dataDir, FileName);
        if (!File.Exists(path)) return [];
        try
        {
            return (JsonSerializer.Deserialize<List<DoneEntry>>(File.ReadAllText(path), Json) ?? [])
                .Where(e => !string.IsNullOrEmpty(e.Id))
                .ToList();
        }
        catch (JsonException)
        {
            File.Move(path, path + ".bad", overwrite: true);
            return [];
        }
    }

    public static IReadOnlySet<string> Ids(string dataDir) =>
        Load(dataDir).Select(e => e.Id).ToHashSet(StringComparer.Ordinal);

    /// <summary>Checks off <paramref name="id"/> (again, if already there) and prunes old entries.</summary>
    public static void Add(string dataDir, string id, DateTimeOffset now)
    {
        var kept = Load(dataDir).Where(e => e.Id != id && now - e.DoneAt < Keep).ToList();
        kept.Add(new DoneEntry(id, now));
        Directory.CreateDirectory(dataDir);
        AtomicFile.WriteAllText(Path.Combine(dataDir, FileName), JsonSerializer.Serialize(kept, Json));
    }
}
