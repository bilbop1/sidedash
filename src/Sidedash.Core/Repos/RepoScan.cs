using System.Text.RegularExpressions;
using Sidedash.Core.Common;

namespace Sidedash.Core.Repos;

public static partial class RepoScan
{
    [GeneratedRegex(@"^Codex\\\d{4}-\d{2}-\d{2}(\\|$)", RegexOptions.IgnoreCase)]
    private static partial Regex CodexScratch();

    /// <summary>True for paths (relative to a scan root) containing a <c>node_modules</c> or <c>.worktrees</c> segment, or under <c>Codex\yyyy-MM-dd</c>.</summary>
    public static bool ShouldSkip(string relativeDir)
    {
        var path = relativeDir.Replace('/', '\\');
        foreach (var segment in path.Split('\\'))
        {
            if (segment.Equals("node_modules", StringComparison.OrdinalIgnoreCase) ||
                segment.Equals(".worktrees", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return CodexScratch().IsMatch(path);
    }

    /// <summary>
    /// Directories under <paramref name="root"/> holding a <c>.git</c> entry (folder, or file for worktrees), up to
    /// <paramref name="depth"/> levels below the root (the root is level 0). Found repos aren't searched further.
    /// </summary>
    public static IEnumerable<string> FindRepos(string root, int depth)
    {
        if (!Directory.Exists(root)) yield break;

        var stack = new Stack<(string Path, int Level)>();
        stack.Push((root, 0));
        while (stack.Count > 0)
        {
            var (dir, level) = stack.Pop();
            if (IsRepo(dir))
            {
                yield return dir;
                continue;
            }
            if (level >= depth) continue;

            foreach (var child in SubDirectories(dir))
            {
                if (ShouldSkip(Path.GetRelativePath(root, child))) continue;
                stack.Push((child, level + 1));
            }
        }
    }

    private static bool IsRepo(string dir)
    {
        var git = Path.Combine(dir, ".git");
        return Directory.Exists(git) || File.Exists(git);
    }

    private static string[] SubDirectories(string dir)
    {
        try
        {
            return Directory.GetDirectories(dir)
                .Where(d => !new DirectoryInfo(d).Attributes.HasFlag(FileAttributes.ReparsePoint))
                .ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static RepoRow ToRow(RepoInfo r, DateTimeOffset now, TimeZoneInfo tz)
    {
        var ago = RelativeTime.Ago(now, r.LastCommit, tz);
        return new RepoRow(r.Name, r.Uncommitted > 0 ? $"{r.Uncommitted} uncommitted · {ago}" : ago);
    }
}