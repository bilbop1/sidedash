using System.Text.Json;
using Sidedash.Core.Storage;

namespace Sidedash.Core.Push;

/// <summary><c>push-state.json</c>: the last local date the "Today" push was sent, so a day is never pushed twice.</summary>
public static class PushStateStore
{
    private sealed record State(DateOnly? LastSentDate);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private const string FileName = "push-state.json";

    public static DateOnly? LastSent(string dataDir)
    {
        var path = Path.Combine(dataDir, FileName);
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<State>(File.ReadAllText(path), Json)?.LastSentDate;
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return null;
        }
    }

    /// <summary>Call only after a successful send.</summary>
    public static void Save(string dataDir, DateOnly sent)
    {
        Directory.CreateDirectory(dataDir);
        AtomicFile.WriteAllText(Path.Combine(dataDir, FileName), JsonSerializer.Serialize(new State(sent), Json));
    }
}
