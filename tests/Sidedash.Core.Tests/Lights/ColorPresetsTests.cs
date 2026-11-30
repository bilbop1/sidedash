using Sidedash.Core.Lights;

namespace Sidedash.Core.Tests.Lights;

public class ColorPresetsTests
{
    [Fact]
    public void Presets_Are12InSpecOrder()
    {
        Assert.Equal(
            ["Warm white", "Daylight", "Candle", "Red", "Pink", "Purple", "Blue", "Cyan", "Green", "Lime", "Amber", "Coral"],
            ColorPresets.All.Select(p => p.Name));
        Assert.Equal(
            ["#ffd3a1", "#f4f1ea", "#ff5a00", "#ff0000", "#ff006e", "#8c00ff", "#0018ff", "#00e6ff", "#00ff14", "#a5ff00", "#ffa000", "#ff2808"],
            ColorPresets.All.Select(p => p.Hex));
        Assert.Equal(2700, ColorPresets.All[0].Kelvin);
        Assert.Equal(5000, ColorPresets.All[1].Kelvin);
        Assert.All(ColorPresets.All.Skip(2), p => Assert.Null(p.Kelvin));
    }

    [Fact]
    public void HueToRgb_PrimaryColors()
    {
        Assert.Equal((255, 0, 0), ColorPresets.HueToRgb(0));
        Assert.Equal((255, 255, 0), ColorPresets.HueToRgb(60));
        Assert.Equal((0, 255, 0), ColorPresets.HueToRgb(120));
        Assert.Equal((0, 255, 255), ColorPresets.HueToRgb(180));
        Assert.Equal((0, 0, 255), ColorPresets.HueToRgb(240));
        Assert.Equal((255, 0, 255), ColorPresets.HueToRgb(300));
        Assert.Equal((255, 0, 0), ColorPresets.HueToRgb(360));
    }
}
