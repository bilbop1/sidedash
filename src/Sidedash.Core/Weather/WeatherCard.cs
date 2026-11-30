namespace Sidedash.Core.Weather;

/// <summary>One hour of the strip. <paramref name="Icon"/> is a page icon key (see <see cref="OpenMeteo.IconFor"/>), null when unknown.</summary>
public sealed record HourPoint(DateTimeOffset Time, double TempF, int PrecipProb, string? Icon = null);

public sealed record RainWindow(DateTimeOffset Start, DateTimeOffset End, int PeakProb)
{
    public string Label => $"Rain {PeakProb}% · {FormatRange(Start, End)}";

    private static string FormatRange(DateTimeOffset start, DateTimeOffset end)
    {
        var startSuffix = Suffix(start.Hour);
        var endSuffix = Suffix(end.Hour);
        return startSuffix == endSuffix
            ? $"{Hour12(start.Hour)}–{Hour12(end.Hour)} {endSuffix}"
            : $"{Hour12(start.Hour)} {startSuffix}–{Hour12(end.Hour)} {endSuffix}";
    }

    private static int Hour12(int hour) => hour % 12 == 0 ? 12 : hour % 12;

    private static string Suffix(int hour) => hour < 12 ? "am" : "pm";
}

public sealed record WeatherCard(
    int NowTempF,
    string Condition,
    int HighF,
    int LowF,
    int FeelsF,
    IReadOnlyList<HourPoint> Curve,
    RainWindow? Rain,
    string Icon = "cloudy",
    int? HumidityPct = null,
    int? WindMph = null);
