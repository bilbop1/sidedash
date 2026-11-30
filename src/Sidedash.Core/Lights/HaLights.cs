using System.Globalization;
using System.Text.Json;

namespace Sidedash.Core.Lights;

public static class HaLights
{
    private const string UnavailableProblem = "Lights unavailable";
    private const string MalformedProblem = "Unexpected response from Home Assistant";
    private const double KelvinNameToleranceK = 400;
    private const double RgbNameDistance = 60;

    public static LightsCard MapState(string stateJson, LightTarget target, IReadOnlyList<SceneButton> scenes)
    {
        try
        {
            using var doc = JsonDocument.Parse(stateJson);
            return Map(doc.RootElement, target, scenes);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return Problem(target, scenes, MalformedProblem);
        }
    }

    /// <summary>
    /// A target made of several entities reads as one light: the first member that is on speaks for it, else the first
    /// that is reachable. Only when every member is unreachable is the target a problem.
    /// </summary>
    public static LightsCard MapStates(IReadOnlyList<string> stateJsons, LightTarget target, IReadOnlyList<SceneButton> scenes)
    {
        LightsCard? reachable = null, first = null;
        foreach (var json in stateJsons)
        {
            var card = MapState(json, target, scenes);
            if (card.On) return card;
            first ??= card;
            if (card.Available) reachable ??= card;
        }
        return reachable ?? first ?? Problem(target, scenes, UnavailableProblem);
    }

    /// <summary>What a quick tile shows. A white (colour temperature) light has no hex of its own, so it gets a warm white.</summary>
    public static LightTargetState Summary(LightsCard card) =>
        new(card.TargetLabel, card.Available, card.On, card.BrightnessPct,
            card.On ? card.ColorHex ?? ColorPresets.All[0].Hex : null);

    public static LightsCard Problem(LightTarget target, IReadOnlyList<SceneButton> scenes, string problem) =>
        new(target.Label, Available: false, On: false, BrightnessPct: null, ColorLabel: "Unavailable",
            ColorHex: null, HueDegrees: null, scenes, problem);

    private static LightsCard Map(JsonElement root, LightTarget target, IReadOnlyList<SceneButton> scenes)
    {
        var state = root.GetProperty("state").GetString();
        if (state is "unavailable" or "unknown")
            return Problem(target, scenes, UnavailableProblem);

        if (state != "on")
            return new LightsCard(target.Label, true, false, null, "Off", null, null, scenes, null);

        root.TryGetProperty("attributes", out var attrs);
        var hasAttrs = attrs.ValueKind == JsonValueKind.Object;

        int? brightnessPct = null;
        if (hasAttrs && TryNumber(attrs, "brightness", out var brightness))
            brightnessPct = Math.Clamp((int)Math.Round(brightness / 255.0 * 100.0, MidpointRounding.AwayFromZero), 1, 100);

        var mode = hasAttrs && attrs.TryGetProperty("color_mode", out var m) && m.ValueKind == JsonValueKind.String
            ? m.GetString()
            : null;

        var hasKelvin = TryNumber(attrs, "color_temp_kelvin", out var kelvin);
        var hasRgb = TryRgb(attrs, out var rgb);

        // Home Assistant also reports an approximate rgb_color in color_temp mode, so color_mode decides.
        var useKelvin = mode switch
        {
            "color_temp" => hasKelvin,
            "rgb" or "hs" or "xy" or "rgbw" or "rgbww" => false,
            "onoff" or "brightness" => false,
            _ => hasKelvin && !hasRgb,
        };
        var useRgb = !useKelvin && hasRgb && mode is not ("onoff" or "brightness");

        if (useKelvin)
            return new LightsCard(target.Label, true, true, brightnessPct, KelvinLabel((int)Math.Round(kelvin)),
                null, null, scenes, null);

        if (useRgb)
        {
            var hex = $"#{rgb.R:x2}{rgb.G:x2}{rgb.B:x2}";
            return new LightsCard(target.Label, true, true, brightnessPct, RgbLabel(rgb), hex, Hue(rgb), scenes, null);
        }

        return new LightsCard(target.Label, true, true, brightnessPct, "On", null, null, scenes, null);
    }

    private static string KelvinLabel(int kelvin)
    {
        ColorPreset? best = null;
        var bestDistance = double.MaxValue;
        foreach (var preset in ColorPresets.All)
        {
            if (preset.Kelvin is not { } k) continue;
            var distance = Math.Abs(k - kelvin);
            if (distance < bestDistance) (best, bestDistance) = (preset, distance);
        }

        var name = best is not null && bestDistance <= KelvinNameToleranceK ? best.Name : "White";
        return string.Create(CultureInfo.InvariantCulture, $"{name} · {kelvin}K");
    }

    private static string RgbLabel((int R, int G, int B) rgb)
    {
        ColorPreset? best = null;
        var bestDistance = double.MaxValue;
        foreach (var preset in ColorPresets.All)
        {
            var (r, g, b) = ColorPresets.ParseHex(preset.Hex);
            var distance = Math.Sqrt(Sq(r - rgb.R) + Sq(g - rgb.G) + Sq(b - rgb.B));
            if (distance < bestDistance) (best, bestDistance) = (preset, distance);
        }

        return best is not null && bestDistance <= RgbNameDistance ? best.Name : "Custom";
    }

    private static double Hue((int R, int G, int B) rgb)
    {
        double r = rgb.R / 255.0, g = rgb.G / 255.0, b = rgb.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var delta = max - Math.Min(r, Math.Min(g, b));
        if (delta == 0) return 0;

        var hue = max == r ? (g - b) / delta % 6.0
            : max == g ? (b - r) / delta + 2.0
            : (r - g) / delta + 4.0;
        hue *= 60.0;
        return hue < 0 ? hue + 360.0 : hue;
    }

    private static bool TryNumber(JsonElement attrs, string name, out double value)
    {
        value = 0;
        return attrs.ValueKind == JsonValueKind.Object
            && attrs.TryGetProperty(name, out var el)
            && el.ValueKind == JsonValueKind.Number
            && el.TryGetDouble(out value);
    }

    private static bool TryRgb(JsonElement attrs, out (int R, int G, int B) rgb)
    {
        rgb = default;
        if (attrs.ValueKind != JsonValueKind.Object
            || !attrs.TryGetProperty("rgb_color", out var el)
            || el.ValueKind != JsonValueKind.Array
            || el.GetArrayLength() < 3)
            return false;

        var channels = new int[3];
        for (var i = 0; i < 3; i++)
        {
            var item = el[i];
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetDouble(out var v)) return false;
            channels[i] = Math.Clamp((int)Math.Round(v), 0, 255);
        }

        rgb = (channels[0], channels[1], channels[2]);
        return true;
    }

    private static double Sq(int v) => (double)v * v;
}
