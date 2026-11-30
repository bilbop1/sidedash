using System.Text;
using System.Text.Json;

namespace Sidedash.Core.Lights;

public static class HaCommands
{
    public static (string Path, string Body) TurnOn(
        string entityId, (int R, int G, int B)? rgb = null, int? kelvin = null, int? brightnessPct = null)
    {
        return ("/api/services/light/turn_on", Build(w =>
        {
            WriteEntity(w, entityId);
            if (rgb is { } c)
            {
                w.WriteStartArray("rgb_color");
                w.WriteNumberValue(c.R);
                w.WriteNumberValue(c.G);
                w.WriteNumberValue(c.B);
                w.WriteEndArray();
            }
            if (kelvin is { } k) w.WriteNumber("color_temp_kelvin", k);
            if (brightnessPct is { } b) w.WriteNumber("brightness_pct", b);
        }));
    }

    public static (string Path, string Body) TurnOff(string entityId) =>
        ("/api/services/light/turn_off", Build(w => WriteEntity(w, entityId)));

    public static (string Path, string Body) Scene(string sceneEntityId) =>
        ("/api/services/scene/turn_on", Build(w => w.WriteString("entity_id", sceneEntityId)));

    /// <summary>One entity is a string; a comma-separated list becomes the array Home Assistant accepts.</summary>
    private static void WriteEntity(Utf8JsonWriter w, string entityId)
    {
        var ids = entityId.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (ids.Length <= 1)
        {
            w.WriteString("entity_id", ids.Length == 1 ? ids[0] : entityId);
            return;
        }
        w.WriteStartArray("entity_id");
        foreach (var id in ids) w.WriteStringValue(id);
        w.WriteEndArray();
    }

    private static string Build(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
