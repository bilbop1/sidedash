using Sidedash.Core.Lights;

namespace Sidedash.Core.Tests.Lights;

public class HaCommandsTests
{
    [Fact]
    public void TurnOn_OmitsNulls()
    {
        Assert.Equal(("/api/services/light/turn_on", "{\"entity_id\":\"light.all_lights\"}"),
            HaCommands.TurnOn("light.all_lights"));
        Assert.Equal(("/api/services/light/turn_on", "{\"entity_id\":\"light.all_lights\",\"rgb_color\":[255,77,77]}"),
            HaCommands.TurnOn("light.all_lights", rgb: (255, 77, 77)));
    }

    [Fact]
    public void TurnOn_PropertyOrder()
    {
        var (_, body) = HaCommands.TurnOn("light.x", rgb: (1, 2, 3), kelvin: 2700, brightnessPct: 40);
        Assert.Equal("{\"entity_id\":\"light.x\",\"rgb_color\":[1,2,3],\"color_temp_kelvin\":2700,\"brightness_pct\":40}", body);
    }

    [Fact]
    public void TurnOn_KelvinAndBrightnessOnly()
    {
        var (path, body) = HaCommands.TurnOn("light.x", kelvin: 5000, brightnessPct: 100);
        Assert.Equal("/api/services/light/turn_on", path);
        Assert.Equal("{\"entity_id\":\"light.x\",\"color_temp_kelvin\":5000,\"brightness_pct\":100}", body);
    }

    [Fact]
    public void SeveralEntities_GoOutAsAnArray()
    {
        Assert.Equal(("/api/services/light/turn_off", "{\"entity_id\":[\"light.room_strips\",\"light.nook_strip\"]}"),
            HaCommands.TurnOff("light.room_strips, light.nook_strip"));
        var (_, body) = HaCommands.TurnOn("light.a,light.b", brightnessPct: 40);
        Assert.Equal("{\"entity_id\":[\"light.a\",\"light.b\"],\"brightness_pct\":40}", body);
    }

    [Fact]
    public void TurnOff_And_Scene()
    {
        Assert.Equal(("/api/services/light/turn_off", "{\"entity_id\":\"light.nook_lights\"}"),
            HaCommands.TurnOff("light.nook_lights"));
        Assert.Equal(("/api/services/scene/turn_on", "{\"entity_id\":\"scene.bright\"}"),
            HaCommands.Scene("scene.bright"));
    }
}
