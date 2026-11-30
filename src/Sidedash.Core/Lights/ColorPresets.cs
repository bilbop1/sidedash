namespace Sidedash.Core.Lights;

public sealed record ColorPreset(string Name, string Hex, int? Kelvin);

/// <summary>One switchable light. <see cref="EntityId"/> may list several entities, comma-separated, that act as one.</summary>
public sealed record LightTarget(string Label, string EntityId)
{
    public IReadOnlyList<string> EntityIds() =>
        EntityId.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>The at-a-glance state of one target, for its quick tile.</summary>
public sealed record LightTargetState(string Label, bool Available, bool On, int? BrightnessPct, string? ColorHex);

public sealed record SceneButton(string Label, string EntityId);

public sealed record LightsCard(
    string TargetLabel,
    bool Available,
    bool On,
    int? BrightnessPct,
    string ColorLabel,
    string? ColorHex,
    double? HueDegrees,
    IReadOnlyList<SceneButton> Scenes,
    string? Problem)
{
    /// <summary>Every configured target, in config order.</summary>
    public IReadOnlyList<LightTargetState>? Targets { get; init; }

    /// <summary>Which of <see cref="Targets"/> the colour, brightness and scene controls act on.</summary>
    public int TargetIndex { get; init; }
}

public static class ColorPresets
{
    public static IReadOnlyList<ColorPreset> All { get; } =
    [
        new("Warm white", "#ffd3a1", 2700),
        new("Daylight", "#f4f1ea", 5000),
        new("Candle", "#ff5a00", null),
        new("Red", "#ff0000", null),
        new("Pink", "#ff006e", null),
        new("Purple", "#8c00ff", null),
        new("Blue", "#0018ff", null),
        new("Cyan", "#00e6ff", null),
        new("Green", "#00ff14", null),
        new("Lime", "#a5ff00", null),
        new("Amber", "#ffa000", null),
        new("Coral", "#ff2808", null),
    ];

    /// <summary>HSV with S=1, V=1.</summary>
    public static (int R, int G, int B) HueToRgb(double hueDegrees)
    {
        var h = hueDegrees % 360.0;
        if (h < 0) h += 360.0;

        var sector = h / 60.0;
        var x = 1.0 - Math.Abs(sector % 2.0 - 1.0);

        var (r, g, b) = (int)sector switch
        {
            0 => (1.0, x, 0.0),
            1 => (x, 1.0, 0.0),
            2 => (0.0, 1.0, x),
            3 => (0.0, x, 1.0),
            4 => (x, 0.0, 1.0),
            _ => (1.0, 0.0, x),
        };

        return (ToByte(r), ToByte(g), ToByte(b));
    }

    internal static (int R, int G, int B) ParseHex(string hex) =>
        (Convert.ToInt32(hex.Substring(1, 2), 16),
         Convert.ToInt32(hex.Substring(3, 2), 16),
         Convert.ToInt32(hex.Substring(5, 2), 16));

    private static int ToByte(double unit) => (int)Math.Round(unit * 255.0, MidpointRounding.AwayFromZero);
}
