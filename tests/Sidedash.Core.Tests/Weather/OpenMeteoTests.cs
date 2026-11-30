using Sidedash.Core.Weather;

namespace Sidedash.Core.Tests.Weather;

public class OpenMeteoTests
{
    private static readonly TimeZoneInfo Chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly DateOnly Day = new(2026, 11, 2);

    private static DateTimeOffset Local(int dayOffset, int hour, int minute = 0)
    {
        var dt = Day.AddDays(dayOffset).ToDateTime(new TimeOnly(hour, minute));
        return new DateTimeOffset(dt, Chicago.GetUtcOffset(dt));
    }

    private static WeatherCard Parse(string json, DateTimeOffset now) => OpenMeteo.Parse(json, now, Chicago);

    [Fact]
    public void BuildUri_HasExpectedQuery()
    {
        var uri = OpenMeteo.BuildUri(40.7128, -74.0060).ToString();
        Assert.StartsWith("https://api.open-meteo.com/v1/forecast?", uri);
        Assert.Contains("latitude=40.7128", uri);
        Assert.Contains("longitude=-74.006", uri);
        Assert.Contains("current=temperature_2m,apparent_temperature,weather_code,relative_humidity_2m,is_day,wind_speed_10m", uri);
        Assert.Contains("hourly=temperature_2m,precipitation_probability,weather_code,is_day", uri);
        Assert.Contains("wind_speed_unit=mph", uri);
        Assert.Contains("daily=temperature_2m_max,temperature_2m_min", uri);
        Assert.Contains("temperature_unit=fahrenheit", uri);
        Assert.Contains("timezone=America%2FChicago", uri);
        Assert.Contains("forecast_days=2", uri);
    }

    [Fact]
    public void Parse_CurveRunsFromCurrentHourTwelveHoursAhead()
    {
        var card = Parse(OpenMeteoFixture.Make(Day), Local(0, 9, 41));
        Assert.Equal(13, card.Curve.Count);
        Assert.Equal(Local(0, 9), card.Curve[0].Time);
        Assert.Equal(Local(0, 21), card.Curve[^1].Time);
    }

    [Fact]
    public void Parse_LateEvening_CrossesMidnight()
    {
        var card = Parse(OpenMeteoFixture.Make(Day, currentHour: 19, currentMinute: 10), Local(0, 19, 10));
        Assert.Equal(Local(0, 19), card.Curve[0].Time);
        Assert.Equal(Local(1, 7), card.Curve[^1].Time);
        Assert.Equal(13, card.Curve.Count);
    }

    [Fact]
    public void Parse_EarlyMorning_StopsTwelveHoursOut()
    {
        var card = Parse(OpenMeteoFixture.Make(Day, currentHour: 5, currentMinute: 30), Local(0, 5, 30));
        Assert.Equal(13, card.Curve.Count);
        Assert.Equal(Local(0, 17), card.Curve[^1].Time);
    }

    [Fact]
    public void Parse_CurrentDetails()
    {
        var json = OpenMeteoFixture.Make(Day, code: 0,
            currentExtra: ",\"relative_humidity_2m\":76.6,\"is_day\":0,\"wind_speed_10m\":5.4");
        var card = Parse(json, Local(0, 9, 41));
        Assert.Equal("clear-night", card.Icon);
        Assert.Equal(77, card.HumidityPct);
        Assert.Equal(5, card.WindMph);
    }

    [Fact]
    public void Parse_OldShape_DefaultsDetails()
    {
        var card = Parse(OpenMeteoFixture.Make(Day, code: 3), Local(0, 9, 41));
        Assert.Equal("cloudy", card.Icon);
        Assert.Null(card.HumidityPct);
        Assert.Null(card.WindMph);
        Assert.All(card.Curve, p => Assert.Null(p.Icon));
    }

    [Fact]
    public void Parse_HourlyIcons_UseDayNight()
    {
        var codes = new int[48];
        codes[17] = 61; // 5 pm rain
        var card = Parse(OpenMeteoFixture.Make(Day, hourlyCodesFrom0h: codes), Local(0, 9, 41));
        Assert.Equal("clear-day", card.Curve[0].Icon);   // 9 am
        Assert.Equal("rain", card.Curve[8].Icon);         // 5 pm
        Assert.Equal("clear-night", card.Curve[^1].Icon); // 9 pm
    }

    [Theory]
    [InlineData(0, true, "clear-day")]
    [InlineData(0, false, "clear-night")]
    [InlineData(1, true, "partly-day")]
    [InlineData(2, false, "partly-night")]
    [InlineData(3, true, "cloudy")]
    [InlineData(45, true, "fog")]
    [InlineData(53, true, "drizzle")]
    [InlineData(63, false, "rain")]
    [InlineData(73, true, "snow")]
    [InlineData(86, true, "snow")]
    [InlineData(80, true, "showers-day")]
    [InlineData(82, false, "showers-night")]
    [InlineData(95, true, "thunder")]
    [InlineData(42, true, "cloudy")]
    public void IconFor_MapsWmoCodes(int code, bool isDay, string expected) =>
        Assert.Equal(expected, OpenMeteo.IconFor(code, isDay));

    [Fact]
    public void Parse_RainWindow()
    {
        var probs = Enumerable.Repeat(20, 48).ToArray();
        probs[16] = probs[17] = probs[18] = 70;
        var card = Parse(OpenMeteoFixture.Make(Day, hourlyProbsFrom0h: probs), Local(0, 9, 41));
        Assert.NotNull(card.Rain);
        Assert.Equal(Local(0, 16), card.Rain!.Start);
        Assert.Equal(Local(0, 19), card.Rain.End);
        Assert.Equal(70, card.Rain.PeakProb);
        Assert.Equal("Rain 70% · 4–7 pm", card.Rain.Label);
    }

    [Fact]
    public void Parse_RainWindow_SpanningNoon_ShowsBothPeriods()
    {
        var probs = new int[48];
        probs[11] = 45; probs[12] = 45; probs[13] = 30;
        var card = Parse(OpenMeteoFixture.Make(Day, hourlyProbsFrom0h: probs), Local(0, 9, 41));
        Assert.Equal("Rain 45% · 11 am–1 pm", card.Rain!.Label);
    }

    [Fact]
    public void RainWindow_Label_UsesNoonAndMidnight()
    {
        var w = new RainWindow(Local(0, 11), Local(0, 12), 50);
        Assert.Equal("Rain 50% · 11 am–12 pm", w.Label);
        var m = new RainWindow(Local(0, 22), Local(1, 0), 50);
        Assert.Equal("Rain 50% · 10 pm–12 am", m.Label);
    }

    [Fact]
    public void Parse_NoRain_NullWindow()
    {
        var card = Parse(OpenMeteoFixture.Make(Day), Local(0, 9, 41));
        Assert.Null(card.Rain);
    }

    [Fact]
    public void Parse_RainBelowCurveStart_IsIgnored()
    {
        var probs = new int[48];
        probs[3] = 90;
        var card = Parse(OpenMeteoFixture.Make(Day, hourlyProbsFrom0h: probs), Local(0, 9, 41));
        Assert.Null(card.Rain);
    }

    [Fact]
    public void ConditionFor_MapsWmoCodes()
    {
        Assert.Equal("Partly cloudy", OpenMeteo.ConditionFor(2));
        Assert.Equal("Clear", OpenMeteo.ConditionFor(0));
        Assert.Equal("Mostly clear", OpenMeteo.ConditionFor(1));
        Assert.Equal("Overcast", OpenMeteo.ConditionFor(3));
        Assert.Equal("Fog", OpenMeteo.ConditionFor(48));
        Assert.Equal("Drizzle", OpenMeteo.ConditionFor(53));
        Assert.Equal("Rain", OpenMeteo.ConditionFor(65));
        Assert.Equal("Snow", OpenMeteo.ConditionFor(75));
        Assert.Equal("Showers", OpenMeteo.ConditionFor(81));
        Assert.Equal("Thunderstorms", OpenMeteo.ConditionFor(96));
        Assert.Equal("—", OpenMeteo.ConditionFor(42));
    }

    [Fact]
    public void Parse_RoundsTemps()
    {
        var card = Parse(
            OpenMeteoFixture.Make(Day, nowTemp: 67.6, feels: 64.4, high: 80.5, low: 49.2, code: 3),
            Local(0, 9, 41));
        Assert.Equal(68, card.NowTempF);
        Assert.Equal(64, card.FeelsF);
        Assert.Equal(81, card.HighF);
        Assert.Equal(49, card.LowF);
        Assert.Equal("Overcast", card.Condition);
    }

    [Fact]
    public void Parse_RoundsCurveTemps()
    {
        var temps = Enumerable.Repeat(60.0, 48).ToArray();
        temps[9] = 67.6;
        var card = Parse(OpenMeteoFixture.Make(Day, hourlyTempsFrom0h: temps), Local(0, 9, 41));
        Assert.Equal(67.6, card.Curve[0].TempF, 3);
    }
}
