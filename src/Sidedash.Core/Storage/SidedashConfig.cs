using Sidedash.Core.Lights;

namespace Sidedash.Core.Storage;

public sealed record SidedashConfig
{
    public double Latitude { get; init; } = 40.7128;
    public double Longitude { get; init; } = -74.0060;
    public string TimeZone { get; init; } = "America/New_York";
    public string MonitorName { get; init; } = "YOUR_MONITOR_EDID";

    public string EarningsUrl { get; init; } = "";
    public string HaBaseUrl { get; init; } = "http://homeassistant.local:8123";

    public IReadOnlyList<LightTarget> LightTargets { get; init; } =
    [
        new("All", "light.all_lights"),
        new("Room", "light.room_lights"),
        new("Nook", "light.nook_lights"),
        new("PC", "light.pc_lighting"),
    ];

    public IReadOnlyList<SceneButton> Scenes { get; init; } =
    [
        new("Bright", "scene.bright"),
        new("Warm", "scene.warm_evening"),
        new("Gaming", "scene.gaming"),
        new("Movie", "scene.movie"),
        new("Night", "scene.night"),
    ];

    public IReadOnlyList<string> RepoRoots { get; init; } =
        [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents")];

    public int RepoDepth { get; init; } = 3;

    public string SunshadeOnHotkey { get; init; } = "";
    public string SunshadeOffHotkey { get; init; } = "Ctrl+Alt+Shift+F11";

    public int FocusMinutes { get; init; } = 25;
    public string? FocusScene { get; init; }

    public int WeatherIntervalSec { get; init; } = 300;
    public int EarningsIntervalSec { get; init; } = 60;
    public int CanvasIntervalSec { get; init; } = 1800;
    public int LightsIntervalSec { get; init; } = 30;
    public int ReposIntervalSec { get; init; } = 600;
    public int PcIntervalSec { get; init; } = 10;
    public int RemindersIntervalSec { get; init; } = 300;

    /// <summary>Local hour (in <see cref="TimeZone"/>) of the daily "Today" phone push; sent later the same day if missed.</summary>
    public int PushHour { get; init; } = 8;

    /// <summary>Substrings identifying headset playback endpoints for CoreAudio output toggling.</summary>
    public IReadOnlyList<string> AudioHeadsetMatches { get; init; } = ["Headset", "Headphones"];

    /// <summary>Preferred speaker/monitor playback endpoint substrings when toggling away from a headset.</summary>
    public IReadOnlyList<string> AudioSpeakerMatches { get; init; } = ["Speakers", "Monitor", "Realtek"];

    /// <summary>Virtual or secondary playback endpoint substrings to skip when toggling default audio output.</summary>
    public IReadOnlyList<string> AudioIgnoredMatches { get; init; } =
    [
        "Steam Streaming",
        "AudioRelay",
        "NVIDIA Broadcast",
        "Oculus",
        "Virtual Desktop",
    ];

    /// <summary>When true, the top-right card opens on the 2-page Emulated Stream Deck (click '$' to peek Earnings).</summary>
    public bool DeckDefaultView { get; init; } = true;

    /// <summary>Optional local HTTP bridge base URL (e.g. "http://127.0.0.1:16086") serving /api/deck-state and /api/deck-action.</summary>
    public string DeckBridgeBaseUrl { get; init; } = "";

    /// <summary>Global hotkey sent by the Deck "QuickRec" tile (empty disables).</summary>
    public string QuickRecHotkey { get; init; } = "Ctrl+Alt+R";

    /// <summary>Optional Home Assistant script name invoked by the Deck "Bedtime" tile (e.g. "house_all_off").</summary>
    public string DeckBedtimeScript { get; init; } = "";

    /// <summary>Optional Home Assistant script name invoked by the Deck "All On" tile (e.g. "house_all_on").</summary>
    public string DeckAllLightsOnScript { get; init; } = "";

    /// <summary>Optional Home Assistant input_boolean or scene entity invoked by the Deck "Ambient" tile.</summary>
    public string DeckSceneToggleEntity { get; init; } = "";
}