using Sidedash.Core.Earnings;

namespace Sidedash.App.Sources;

internal static class EarningsSource
{
    /// <summary>Read-only GET of the configured earnings dashboard JSON endpoint.</summary>
    /// <summary>
    /// The poller keeps the raw JSON and maps it on every post against today in the config zone, so a failed fetch after
    /// midnight shows an empty "Today" instead of yesterday's amount. A fetch still parses once so bad JSON fails the attempt.
    /// </summary>
    public static Poller<string> Create(SourceEnv env) => new(
        "earnings",
        TimeSpan.FromSeconds(env.Config().EarningsIntervalSec),
        async ct =>
        {
            var json = await env.Http.GetStringAsync(env.Config().EarningsUrl, ct);
            _ = ElevenLabsMapper.Map(json, env.Time.GetUtcNow(), env.Tz);
            return json;
        },
        env.Bridge, env.Time,
        (json, now) => ElevenLabsMapper.Map(json, now, env.Tz));
}
