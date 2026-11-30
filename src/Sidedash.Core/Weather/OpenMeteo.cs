using System.Globalization;
using System.Text.Json;

namespace Sidedash.Core.Weather;

public static class OpenMeteo
{
    private const int RainThreshold = 40;

    public static Uri BuildUri(double lat, double lon)
    {
        var inv = CultureInfo.InvariantCulture;
        return new Uri(
            "https://api.open-meteo.com/v1/forecast" +
            $"?latitude={lat.ToString(inv)}&longitude={lon.ToString(inv)}" +
            "&current=temperature_2m,apparent_temperature,weather_code,relative_humidity_2m,is_day,wind_speed_10m" +
            "&hourly=temperature_2m,precipitation_probability,weather_code,is_day" +
            "&daily=temperature_2m_max,temperature_2m_min" +
            "&temperature_unit=fahrenheit&wind_speed_unit=mph&timezone=America%2FChicago&forecast_days=2");
    }

    public static WeatherCard Parse(string json, DateTimeOffset now, TimeZoneInfo tz)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var current = root.GetProperty("current");
        var daily = root.GetProperty("daily");

        var nowTemp = RoundF(current.GetProperty("temperature_2m").GetDouble());
        var feels = RoundF(current.GetProperty("apparent_temperature").GetDouble());
        var code = current.GetProperty("weather_code").GetInt32();
        var condition = ConditionFor(code);
        var icon = IconFor(code, OptInt(current, "is_day") != 0);
        var humidity = OptInt(current, "relative_humidity_2m");
        var wind = OptInt(current, "wind_speed_10m");
        var high = RoundF(daily.GetProperty("temperature_2m_max")[0].GetDouble());
        var low = RoundF(daily.GetProperty("temperature_2m_min")[0].GetDouble());

        var curve = BuildCurve(root.GetProperty("hourly"), now, tz);
        return new WeatherCard(nowTemp, condition, high, low, feels, curve, FindRain(curve), icon, humidity, wind);
    }

    public static string ConditionFor(int wmoCode) => wmoCode switch
    {
        0 => "Clear",
        1 => "Mostly clear",
        2 => "Partly cloudy",
        3 => "Overcast",
        45 or 48 => "Fog",
        >= 51 and <= 57 => "Drizzle",
        >= 61 and <= 67 => "Rain",
        >= 71 and <= 77 => "Snow",
        >= 80 and <= 82 => "Showers",
        85 or 86 => "Snow showers",
        >= 95 and <= 99 => "Thunderstorms",
        _ => "—",
    };

    /// <summary>
    /// Page icon key for a WMO code: clear, partly, cloudy, fog, drizzle, rain, showers, snow, thunder. Sky icons and
    /// showers carry a -day or -night suffix (sun or moon).
    /// </summary>
    public static string IconFor(int wmoCode, bool isDay)
    {
        var dn = isDay ? "-day" : "-night";
        return wmoCode switch
        {
            0 => "clear" + dn,
            1 or 2 => "partly" + dn,
            3 => "cloudy",
            45 or 48 => "fog",
            >= 51 and <= 57 => "drizzle",
            >= 61 and <= 67 => "rain",
            >= 71 and <= 77 or 85 or 86 => "snow",
            >= 80 and <= 82 => "showers" + dn,
            >= 95 and <= 99 => "thunder",
            _ => "cloudy",
        };
    }

    private static List<HourPoint> BuildCurve(JsonElement hourly, DateTimeOffset now, TimeZoneInfo tz)
    {
        var localNow = TimeZoneInfo.ConvertTime(now, tz);
        var start = ToOffset(localNow.DateTime.Date.AddHours(localNow.Hour), tz);
        var end = start.AddHours(12);

        var times = hourly.GetProperty("time");
        var temps = hourly.GetProperty("temperature_2m");
        var probs = hourly.GetProperty("precipitation_probability");
        hourly.TryGetProperty("weather_code", out var codes);
        hourly.TryGetProperty("is_day", out var days);

        var curve = new List<HourPoint>();
        for (var i = 0; i < times.GetArrayLength(); i++)
        {
            var local = DateTime.ParseExact(
                times[i].GetString()!, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None);
            var t = ToOffset(local, tz);
            if (t < start || t > end) continue;

            var temp = temps[i].ValueKind == JsonValueKind.Number ? temps[i].GetDouble() : double.NaN;
            if (double.IsNaN(temp)) continue;
            var prob = probs[i].ValueKind == JsonValueKind.Number ? (int)Math.Round(probs[i].GetDouble()) : 0;
            var hourCode = At(codes, i);
            var icon = hourCode is { } c ? IconFor(c, At(days, i) != 0) : null;
            curve.Add(new HourPoint(t, temp, prob, icon));
        }

        return curve;
    }

    private static RainWindow? FindRain(List<HourPoint> curve)
    {
        var first = curve.FindIndex(p => p.PrecipProb >= RainThreshold);
        if (first < 0) return null;

        var last = first;
        var peak = curve[first].PrecipProb;
        while (last + 1 < curve.Count && curve[last + 1].PrecipProb >= RainThreshold)
        {
            last++;
            peak = Math.Max(peak, curve[last].PrecipProb);
        }

        return new RainWindow(curve[first].Time, curve[last].Time.AddHours(1), peak);
    }

    private static int? OptInt(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? RoundF(v.GetDouble()) : null;

    private static int? At(JsonElement arr, int i) =>
        arr.ValueKind == JsonValueKind.Array && i < arr.GetArrayLength() && arr[i].ValueKind == JsonValueKind.Number
            ? RoundF(arr[i].GetDouble())
            : null;

    private static DateTimeOffset ToOffset(DateTime unspecifiedLocal, TimeZoneInfo tz)
    {
        var dt = DateTime.SpecifyKind(unspecifiedLocal, DateTimeKind.Unspecified);
        return new DateTimeOffset(dt, tz.GetUtcOffset(dt));
    }

    private static int RoundF(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);
}
