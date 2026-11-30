namespace Sidedash.Core.Repos;

public sealed record RepoInfo(string Name, DateTimeOffset LastCommit, int Uncommitted);

public sealed record RepoRow(string Name, string Meta);