using System.ComponentModel;
using System.Diagnostics;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Projects;

// Gives a second tab of a project its own copy and branch, so two agents and two engines never share files.
public sealed class GitWorktrees
{
    internal const string FolderName = "worktrees";
    private const string BranchPrefix = "canopy/";

    private readonly string _root;

    public GitWorktrees(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);

        _root = Path.Combine(dataDirectory, FolderName);
    }

    // Returns the project's folder in the copy, or null when it is not in a git repository with a commit.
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

    // Removes a copy that holds nothing new. One with changes or commits stays, and so does its branch.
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

    // Reads the branch from git's files, because starting git takes too long while the pointer rests on a tab.
    public static string? ReadBranch(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        const string LinkMark = "gitdir: ";
        const string BranchMark = "ref: refs/heads/";

        try
        {
            for (var folder = directory; folder is not null; folder = Path.GetDirectoryName(folder))
            {
                var git = Path.Combine(folder, ".git");

                if (File.Exists(git) && File.ReadAllText(git) is var link && link.StartsWith(LinkMark, StringComparison.Ordinal))
                {
                    git = Path.Combine(folder, link[LinkMark.Length..].Trim());
                }

                var head = Path.Combine(git, "HEAD");

                if (File.Exists(head))
                {
                    var text = File.ReadAllText(head);
                    return text.StartsWith(BranchMark, StringComparison.Ordinal) ? text[BranchMark.Length..].Trim() : null;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Only a detail of the tooltip.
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
