using System.Text.Json;
using System.Text.Json.Serialization;
using Sidedash.Core.Dates;

namespace Sidedash.Core.Storage;

public static class DatesStore
{
    private static readonly JsonSerializerOptions Json = CreateOptions();

    private const string FileName = "dates.json";

    private static JsonSerializerOptions CreateOptions()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return o;
    }

    public static List<DateEntry> Load(string dataDir)
    {
        var path = Path.Combine(dataDir, FileName);
        if (!File.Exists(path)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<DateEntry>>(File.ReadAllText(path), Json) ?? [];
        }
        catch (JsonException)
        {
            File.Move(path, path + ".bad", overwrite: true);
            return [];
        }
    }

    public static void Save(string dataDir, IEnumerable<DateEntry> entries)
    {
        Directory.CreateDirectory(dataDir);
        AtomicFile.WriteAllText(Path.Combine(dataDir, FileName), JsonSerializer.Serialize(entries.ToList(), Json));
    }
}