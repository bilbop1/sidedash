using Sidedash.Core.Repos;
using Sidedash.Core.Tests.Storage;

namespace Sidedash.Core.Tests.Repos;

public class RepoScanTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    [Fact]
    public void ShouldSkip_CodexScratch()
    {
        Assert.True(RepoScan.ShouldSkip(@"Codex\2026-10-28\x"));
        Assert.True(RepoScan.ShouldSkip(@"Codex\2026-10-28"));
        Assert.False(RepoScan.ShouldSkip(@"ChatGPT\bagboostr (pc)"));
        Assert.False(RepoScan.ShouldSkip(@"Codex\notes"));
    }

    [Fact]
    public void ShouldSkip_NodeModulesAndWorktrees()
    {
        Assert.True(RepoScan.ShouldSkip(@"app\node_modules\pkg"));
        Assert.True(RepoScan.ShouldSkip(@".worktrees\sidedash"));
        Assert.True(RepoScan.ShouldSkip(@"Misc\.worktrees"));
        Assert.False(RepoScan.ShouldSkip(@"Misc\my_node_modules_thing"));
    }

    [Fact]
    public void FindRepos_RespectsDepthAndSkips()
    {
        using var dir = new TempDir();
        var root = dir.Path;
        void Repo(string rel) => Directory.CreateDirectory(Path.Combine(root, rel, ".git"));

        Repo("a");                          // depth 1
        Repo(@"group\b");                   // depth 2
        Repo(@"g1\g2\g3\deep");             // depth 4, beyond 3
        Repo(@"node_modules\pkg");          // skipped
        Repo(@".worktrees\w");              // skipped
        Repo(@"Codex\2026-10-28\scratch");  // skipped
        Repo(@"outer");                     // repo
        Repo(@"outer\inner");               // not descended into
        Directory.CreateDirectory(Path.Combine(root, "wt"));
        File.WriteAllText(Path.Combine(root, "wt", ".git"), "gitdir: elsewhere"); // worktree-style .git file

        var found = RepoScan.FindRepos(root, 3).Select(p => Path.GetRelativePath(root, p)).Order().ToList();

        Assert.Equal(new[] { "a", @"group\b", "outer", "wt" }, found);
    }

    [Fact]
    public void FindRepos_MissingRoot_ReturnsEmpty()
    {
        using var dir = new TempDir();
        Assert.Empty(RepoScan.FindRepos(Path.Combine(dir.Path, "nope"), 3));
    }

    [Fact]
    public void ToRow_Dirty()
    {
        var now = new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
        var row = RepoScan.ToRow(new RepoInfo("sidedash", now.AddHours(-1), 6), now, Utc);

        Assert.Equal("sidedash", row.Name);
        Assert.Equal("6 uncommitted · today", row.Meta);
    }

    [Fact]
    public void ToRow_Clean()
    {
        var now = new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
        var row = RepoScan.ToRow(new RepoInfo("x", now.AddDays(-3), 0), now, Utc);

        Assert.Equal("3d", row.Meta);
    }
}
