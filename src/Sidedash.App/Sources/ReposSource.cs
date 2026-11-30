using System.Globalization;
using Sidedash.Core.Repos;

namespace Sidedash.App.Sources;

internal static class ReposSource
{
    private const int Keep = 3;

    public static Poller<IReadOnlyList<RepoRow>> Create(SourceEnv env) => new(
        "repos",
        TimeSpan.FromSeconds(env.Config().ReposIntervalSec),
        ct => Scan(env, ct),
        env.Bridge, env.Time);

    private static async Task<IReadOnlyList<RepoRow>> Scan(SourceEnv env, CancellationToken ct)
    {
        var c = env.Config();
        var dirs = await Task.Run(() => c.RepoRoots
            .SelectMany(root => RepoScan.FindRepos(root, c.RepoDepth))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList(), ct);

        // Last commit for every repo, a few git processes at a time; status only for the winners.
        using var gate = new SemaphoreSlim(4);
        var logs = await Task.WhenAll(dirs.Select(async dir =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var o = await ProcessRunner.Run("git", ["-C", dir, "log", "-1", "--format=%cI"], 5000, ct);
                DateTimeOffset? when = DateTimeOffset.TryParse(o?.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
                    ? parsed : null;
                return (dir, when);
            }
            finally { gate.Release(); }
        }));

        var top = logs.Where(l => l.when is not null).OrderByDescending(l => l.when).Take(Keep).ToList();
        var now = env.Time.GetUtcNow();
        var rows = new List<RepoRow>();
        foreach (var (dir, when) in top)
        {
            var status = await ProcessRunner.Run("git", ["-C", dir, "status", "--porcelain"], 5000, ct);
            var dirty = status is null ? 0 : status.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
            rows.Add(RepoScan.ToRow(new RepoInfo(Path.GetFileName(dir.TrimEnd('\\', '/')), when!.Value, dirty), now, env.Tz));
        }
        return rows;
    }
}
