using Sidedash.Core.Lights;

namespace Sidedash.Core.Tests.Lights;

public class HaLightsTests
{
    private static readonly LightTarget Target = new("All", "light.all_lights");
    private static readonly IReadOnlyList<SceneButton> Scenes =
        [new SceneButton("Bright", "scene.bright"), new SceneButton("Night", "scene.night")];

    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "ha", name));

    [Fact]
    public void MapState_WarmWhite()
    {
        var card = HaLights.MapState(Fixture("light-color-temp.json"), Target, Scenes);

        Assert.True(card.Available);
        Assert.True(card.On);
        Assert.Equal(70, card.BrightnessPct);
        Assert.Equal("Warm white · 2700K", card.ColorLabel);
        Assert.Null(card.ColorHex);
        Assert.Null(card.HueDegrees);
        Assert.Null(card.Problem);
        Assert.Equal("All", card.TargetLabel);
        Assert.Equal(Scenes, card.Scenes);
    }

    [Fact]
    public void MapState_Daylight()
    {
        var json = Fixture("light-color-temp.json").Replace("\"color_temp_kelvin\":2700", "\"color_temp_kelvin\":5200");
        var card = HaLights.MapState(json, Target, Scenes);
        Assert.Equal("Daylight · 5200K", card.ColorLabel);
    }

    [Fact]
    public void MapState_FarFromPresets_IsPlainWhite()
    {
        var json = Fixture("light-color-temp.json").Replace("\"color_temp_kelvin\":2700", "\"color_temp_kelvin\":3800");
        var card = HaLights.MapState(json, Target, Scenes);
        Assert.Equal("White · 3800K", card.ColorLabel);
    }

    [Fact]
    public void MapState_RgbNearRed()
    {
        var json = Fixture("light-rgb.json").Replace("[255,80,70]", "[255,18,12]");
        var card = HaLights.MapState(json, Target, Scenes);

        Assert.True(card.On);
        Assert.Equal(100, card.BrightnessPct);
        Assert.Equal("Red", card.ColorLabel);
        Assert.Equal("#ff120c", card.ColorHex);
        Assert.NotNull(card.HueDegrees);
        Assert.InRange(card.HueDegrees!.Value, 0, 10);
    }

    [Fact]
    public void MapState_RgbFarFromPresets_IsCustom()
    {
        var json = Fixture("light-rgb.json").Replace("[255,80,70]", "[10,10,10]");
        var card = HaLights.MapState(json, Target, Scenes);
        Assert.Equal("Custom", card.ColorLabel);
        Assert.Equal("#0a0a0a", card.ColorHex);
    }

    [Fact]
    public void MapState_Off()
    {
        var card = HaLights.MapState(Fixture("light-off.json"), Target, Scenes);

        Assert.True(card.Available);
        Assert.False(card.On);
        Assert.Null(card.BrightnessPct);
        Assert.Equal("Off", card.ColorLabel);
        Assert.Null(card.ColorHex);
        Assert.Null(card.HueDegrees);
        Assert.Null(card.Problem);
    }

    [Fact]
    public void MapState_Unavailable_DisablesCard()
    {
        var card = HaLights.MapState(Fixture("light-unavailable.json"), Target, Scenes);

        Assert.False(card.Available);
        Assert.False(card.On);
        Assert.Equal("Lights unavailable", card.Problem);
        Assert.Equal(Scenes, card.Scenes);
    }

    [Fact]
    public void MapState_Unknown_DisablesCard()
    {
        var json = Fixture("light-unavailable.json").Replace("unavailable", "unknown");
        var card = HaLights.MapState(json, Target, Scenes);
        Assert.False(card.Available);
        Assert.Equal("Lights unavailable", card.Problem);
    }

    [Fact]
    public void MapState_OnOffGroup_LabelsOn()
    {
        var card = HaLights.MapState(Fixture("light-onoff.json"), Target, Scenes);
        Assert.True(card.On);
        Assert.Null(card.BrightnessPct);
        Assert.Equal("On", card.ColorLabel);
        Assert.Null(card.ColorHex);
    }

    [Fact]
    public void MapState_MalformedJson_IsProblem()
    {
        var card = HaLights.MapState("<html>", Target, Scenes);
        Assert.False(card.Available);
        Assert.NotNull(card.Problem);
    }

    [Fact]
    public void Problem_BuildsUnavailableCard()
    {
        var card = HaLights.Problem(Target, Scenes, "Home Assistant token rejected");
        Assert.False(card.Available);
        Assert.False(card.On);
        Assert.Equal("Home Assistant token rejected", card.Problem);
        Assert.Equal("All", card.TargetLabel);
        Assert.Equal(Scenes, card.Scenes);
    }

    private const string OffJson = "{\"state\":\"off\",\"attributes\":{}}";
    private const string GoneJson = "{\"state\":\"unavailable\",\"attributes\":{}}";

    [Fact]
    public void MapStates_FirstMemberThatIsOnSpeaksForTheTarget()
    {
        var strips = new LightTarget("Strips", "light.room_strips,light.nook_strip");
        var card = HaLights.MapStates([OffJson, Fixture("light-rgb.json")], strips, Scenes);
        Assert.True(card.On);
        Assert.Equal("Strips", card.TargetLabel);
        Assert.NotNull(card.ColorHex);
    }

    [Fact]
    public void MapStates_AllOff_IsOff_AndUnreachableMembersAreIgnored()
    {
        var card = HaLights.MapStates([GoneJson, OffJson], Target, Scenes);
        Assert.True(card.Available);
        Assert.False(card.On);
        Assert.Null(card.Problem);
    }

    [Fact]
    public void MapStates_EveryMemberUnreachable_IsAProblem()
    {
        Assert.False(HaLights.MapStates([GoneJson, GoneJson], Target, Scenes).Available);
        Assert.False(HaLights.MapStates([], Target, Scenes).Available);
    }

    [Fact]
    public void Summary_WhiteLightGetsAWarmTint_OffLightGetsNone()
    {
        var white = HaLights.Summary(HaLights.MapState(Fixture("light-color-temp.json"), Target, Scenes));
        Assert.Equal(new LightTargetState("All", true, true, 70, "#ffd3a1"), white);
        var off = HaLights.Summary(HaLights.MapState(OffJson, Target, Scenes));
        Assert.Equal(new LightTargetState("All", true, false, null, null), off);
    }

    [Fact]
    public void EntityIds_SplitsAndTrims()
    {
        Assert.Equal(["light.a", "light.b"], new LightTarget("X", " light.a , light.b ").EntityIds());
        Assert.Equal(["light.a"], new LightTarget("X", "light.a").EntityIds());
    }
}
