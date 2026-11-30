using System.Globalization;
using System.Text;

namespace Sidedash.Core.Tests.Weather;

/// <summary>Builds Open-Meteo-shaped JSON (local times, no offset) covering 48 hours from midnight of <c>day</c>.</summary>
internal static class OpenMeteoFixture
{
    public static string Make(
        DateOnly day,
        double[]? hourlyTempsFrom0h = null,
        int[]? hourlyProbsFrom0h = null,
        double nowTemp = 60,
        double feels = 58,
        int code = 2,
        double high = 75,
        double low = 50,
        int currentHour = 9,
        int currentMinute = 41,
        string? currentExtra = null,
        int[]? hourlyCodesFrom0h = null)
    {
        var inv = CultureInfo.InvariantCulture;
        var temps = new double[48];
        var probs = new int[48];
        for (var i = 0; i < 48; i++)
        {
            temps[i] = hourlyTempsFrom0h is { } t && i < t.Length ? t[i] : 60;
            probs[i] = hourlyProbsFrom0h is { } p && i < p.Length ? p[i] : 0;
        }

        var start = day.ToDateTime(TimeOnly.MinValue);
        var times = string.Join(",", Enumerable.Range(0, 48)
            .Select(i => $"\"{start.AddHours(i).ToString("yyyy-MM-dd'T'HH:mm", inv)}\""));
        var tempJson = string.Join(",", temps.Select(v => v.ToString("R", inv)));
        var probJson = string.Join(",", probs.Select(v => v.ToString(inv)));
        var nowStamp = start.AddHours(currentHour).AddMinutes(currentMinute).ToString("yyyy-MM-dd'T'HH:mm", inv);
        var d0 = day.ToString("yyyy-MM-dd", inv);
        var d1 = day.AddDays(1).ToString("yyyy-MM-dd", inv);

        var sb = new StringBuilder();
        sb.Append("{\"latitude\":30.44,\"longitude\":-90.44,\"timezone\":\"America/Chicago\",");
        sb.Append($"\"current\":{{\"time\":\"{nowStamp}\",\"interval\":900,\"temperature_2m\":{nowTemp.ToString("R", inv)},");
        sb.Append($"\"apparent_temperature\":{feels.ToString("R", inv)},\"weather_code\":{code.ToString(inv)}{currentExtra}}},");
        var codeJson = hourlyCodesFrom0h is { } hc
            ? $",\"weather_code\":[{string.Join(",", Enumerable.Range(0, 48).Select(i => (i < hc.Length ? hc[i] : 0).ToString(inv)))}]" +
              $",\"is_day\":[{string.Join(",", Enumerable.Range(0, 48).Select(i => (i % 24 is >= 7 and < 18 ? 1 : 0).ToString(inv)))}]"
            : "";
        sb.Append($"\"hourly\":{{\"time\":[{times}],\"temperature_2m\":[{tempJson}],\"precipitation_probability\":[{probJson}]{codeJson}}},");
        sb.Append($"\"daily\":{{\"time\":[\"{d0}\",\"{d1}\"],\"temperature_2m_max\":[{high.ToString("R", inv)},{(high + 1).ToString("R", inv)}],");
        sb.Append($"\"temperature_2m_min\":[{low.ToString("R", inv)},{(low + 1).ToString("R", inv)}]}}}}");
        return sb.ToString();
    }
}
