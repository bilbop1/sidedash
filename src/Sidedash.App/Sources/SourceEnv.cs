using Sidedash.Core.Storage;

namespace Sidedash.App.Sources;

/// <summary>What every source needs: the bridge, live config, secrets, one shared HttpClient, and the clock.</summary>
internal sealed class SourceEnv(
    Bridge bridge, Func<SidedashConfig> config, SecretStore secrets, string dataDir, HttpClient http, TimeProvider time)
{
    public Bridge Bridge { get; } = bridge;
    public Func<SidedashConfig> Config { get; } = config;
    public SecretStore Secrets { get; } = secrets;
    public string DataDir { get; } = dataDir;
    public HttpClient Http { get; } = http;
    public TimeProvider Time { get; } = time;

    /// <summary>The configured zone (America/Chicago by default); "today" for earnings and Coming up is always this, not UTC.</summary>
    public TimeZoneInfo Tz
    {
        get
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(Config().TimeZone); }
            catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                Log.Info("time zone from config not found, using the system zone");
                return TimeZoneInfo.Local;
            }
        }
    }

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Time.GetUtcNow(), Tz).DateTime);
}
