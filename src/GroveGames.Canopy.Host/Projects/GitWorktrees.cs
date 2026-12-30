using System.ComponentModel;
using System.Diagnostics;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Projects;

public sealed class GitWorktrees
{
    internal const string FolderName = "worktrees";
    private const string BranchPrefix = "canopy/";
    private const string GitFolder = ".git";
    private const string HeadFile = "HEAD";

    private readonly string _root;

    public GitWorktrees(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);

        _root = Path.Combine(dataDirectory, FolderName);
    }

    public async Task<string?> CreateAsync(string directory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        var prefix = await RunAsync(directory, ["rev-parse", "--show-prefix"], cancellationToken).ConfigureAwait(false);

        if (prefix is null)
        {
            return null;
        }

        PrivateFiles.CreateDirectory(_root);
        var name = Path.GetFileName(Project.Resolve(directory));

        for (var number = 2; ; number++)
        {
            var path = Path.Combine(_root, $"{name}-{number}");
            var branch = $"{BranchPrefix}{name.Replace(' ', '-')}-{number}";

            if (Directory.Exists(path) || await RunAsync(directory, ["rev-parse", "--verify", "--quiet", "refs/heads/" + branch], cancellationToken).ConfigureAwait(false) is not null)
            {
                continue;
            }

            return await RunAsync(directory, ["worktree", "add", "-b", branch, path], cancellationToken).ConfigureAwait(false) is null
                ? null
                : Path.TrimEndingDirectorySeparator(Path.Combine(path, prefix));
        }
    }

    public async Task<bool> RemoveIfUnchangedAsync(string directory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        var top = await RunAsync(directory, ["rev-parse", "--show-toplevel"], cancellationToken).ConfigureAwait(false);

        if (top is null || Path.GetDirectoryName(Project.Resolve(top)) != Project.Resolve(_root))
        {
            return false;
        }

        var branch = await RunAsync(top, ["symbolic-ref", "--short", "HEAD"], cancellationToken).ConfigureAwait(false);
        var repository = await RunAsync(top, ["rev-parse", "--path-format=absolute", "--git-common-dir"], cancellationToken).ConfigureAwait(false);

        if (branch is null || repository is null || !branch.StartsWith(BranchPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var changes = await RunAsync(top, ["status", "--porcelain"], cancellationToken).ConfigureAwait(false);
        var commits = await RunAsync(top, ["rev-list", "-1", "HEAD", "--not", "--exclude=" + branch, "--branches", "--remotes"], cancellationToken).ConfigureAwait(false);

        if (changes is not "" || commits is not "" || await RunAsync(repository, ["worktree", "remove", top], cancellationToken).ConfigureAwait(false) is null)
        {
            return false;
        }

        await RunAsync(repository, ["branch", "-D", branch], cancellationToken).ConfigureAwait(false);
        return true;
    }

    public static string? ReadBranch(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        const string BranchMark = "ref: refs/heads/";

        try
        {
            if (FindGitFolder(directory) is { } git)
            {
                var text = File.ReadAllText(Path.Combine(git, HeadFile));
                return text.StartsWith(BranchMark, StringComparison.Ordinal) ? text[BranchMark.Length..].Trim() : null;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        return null;
    }

    public static bool IsWorktree(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        try
        {
            return FindGitFolder(directory) is { } git && Path.GetFileName(git) != GitFolder && Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(git))) == FolderName;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string? FindGitFolder(string directory)
    {
        const string LinkMark = "gitdir: ";

        for (var folder = directory; folder is not null; folder = Path.GetDirectoryName(folder))
        {
            var git = Path.Combine(folder, GitFolder);

            if (File.Exists(git) && File.ReadAllText(git) is var link && link.StartsWith(LinkMark, StringComparison.Ordinal))
            {
                git = Path.Combine(folder, link[LinkMark.Length..].Trim());
            }

            if (File.Exists(Path.Combine(git, HeadFile)))
            {
                return git;
            }
        }

        return null;
    }

    private static async Task<string?> RunAsync(string directory, string[] arguments, CancellationToken cancellationToken)
    {
        try
        {
            var result = await CommandRunner.RunAsync(new ProcessStartInfo("git", ["-C", directory, .. arguments]), cancellationToken).ConfigureAwait(false);
            return result.ExitCode == 0 ? result.Output.TrimEnd('\n') : null;
        }
        catch (Win32Exception)
        {
            return null;
        }
    }
}
