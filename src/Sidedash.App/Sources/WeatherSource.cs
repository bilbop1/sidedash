using Sidedash.Core.Weather;

namespace Sidedash.App.Sources;

internal static class WeatherSource
{
    public static Poller<WeatherCard> Create(SourceEnv env) => new(
        "weather",
        TimeSpan.FromSeconds(env.Config().WeatherIntervalSec),
        async ct =>
        {
            var c = env.Config();
            var json = await env.Http.GetStringAsync(OpenMeteo.BuildUri(c.Latitude, c.Longitude), ct);
            return OpenMeteo.Parse(json, env.Time.GetUtcNow(), env.Tz);
        },
        env.Bridge, env.Time);
}
