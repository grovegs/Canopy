namespace GroveGames.Canopy.Host.Projects;

internal static class GitRepository
{
    private const long MaxSize = 1024L * 1024 * 1024;
    private const string GitFolder = ".git";
    private const string IgnoreFile = ".gitignore";
    private const string DefaultBranch = "main";

    private static readonly string[] s_secrets = [".env", ".env.*", "!.env.example", "*.keystore", "*.jks"];

    private static readonly KeyValuePair<string, string>[] s_canopy =
    [
        new("GIT_AUTHOR_NAME", "Canopy"),
        new("GIT_AUTHOR_EMAIL", "canopy@localhost"),
        new("GIT_COMMITTER_NAME", "Canopy"),
        new("GIT_COMMITTER_EMAIL", "canopy@localhost"),
    ];

    public static async Task<bool> CanCreateAsync(string directory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        if (!await GitCommand.CanRunAsync("git", cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        return GitWorktrees.ReadRepository(directory) is null
            || (await GitCommand.RunAsync(directory, ["rev-parse", "--show-prefix"], cancellationToken).ConfigureAwait(false) is not null
                && await GitCommand.RunAsync(directory, ["rev-parse", "--verify", "--quiet", "HEAD"], cancellationToken).ConfigureAwait(false) is null);
    }

    public static async Task<string> CreateAsync(string directory, Func<CancellationToken, Task<string?>> getIgnored, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(getIgnored);

        if (Project.Resolve(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).StartsWith(Project.Resolve(directory), StringComparison.OrdinalIgnoreCase))
        {
            return "This folder holds more than one project. Open the folder of the project instead.";
        }

        var git = Path.Combine(directory, GitFolder);
        var ignore = Path.Combine(directory, IgnoreFile);
        var isNew = GitWorktrees.ReadRepository(directory) is null && !Path.Exists(git);
        var isIgnoreNew = !Path.Exists(ignore);
        var ignored = isIgnoreNew ? await getIgnored(cancellationToken).ConfigureAwait(false) : string.Empty;

        if (ignored is null)
        {
            return "Canopy could not get the .gitignore from GitHub. Check the internet connection, then try again.";
        }

        var problem = "Git could not commit the project. Nothing was changed.";

        try
        {
            if (isIgnoreNew)
            {
                await File.WriteAllTextAsync(ignore, ignored, cancellationToken).ConfigureAwait(false);
            }

            problem = await CommitAsync(directory, isNew, problem, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        if (problem.Length > 0)
        {
            Undo(isNew ? git : null, isIgnoreNew ? ignore : null);
        }

        return problem;
    }

    private static async Task<string> CommitAsync(string directory, bool isNew, string failure, CancellationToken cancellationToken)
    {
        if (isNew)
        {
            var branch = await GitCommand.RunAsync(directory, ["config", "init.defaultBranch"], cancellationToken).ConfigureAwait(false);

            if (await GitCommand.RunAsync(directory, ["init", "--quiet", "--initial-branch=" + (string.IsNullOrEmpty(branch) ? DefaultBranch : branch)], cancellationToken).ConfigureAwait(false) is null)
            {
                return failure;
            }

            var info = Directory.CreateDirectory(Path.Combine(directory, GitFolder, "info")).FullName;
            await File.AppendAllLinesAsync(Path.Combine(info, "exclude"), s_secrets, cancellationToken).ConfigureAwait(false);
        }

        if (await GitCommand.ListAsync(directory, ["ls-files", "--others", "--exclude-standard", "-z"], [], cancellationToken).ConfigureAwait(false) is not { } files)
        {
            return failure;
        }

        if (files.FirstOrDefault(static file => file.EndsWith('/')) is { } inner)
        {
            return $"There is another git repository inside the project, in {inner.TrimEnd('/')}. Ask the agent how to put them together.";
        }

        if (files.Sum(file => new FileInfo(Path.Combine(directory, file)) is { Exists: true } info ? info.Length : 0) > MaxSize)
        {
            return "The project has more than 1 GB of files to commit. List the ones that do not belong to it in a .gitignore, then try again.";
        }

        var hasName = !string.IsNullOrEmpty(await GitCommand.RunAsync(directory, ["config", "user.name"], cancellationToken).ConfigureAwait(false))
            && !string.IsNullOrEmpty(await GitCommand.RunAsync(directory, ["config", "user.email"], cancellationToken).ConfigureAwait(false));

        return await GitCommand.RunAsync(directory, ["add", "--all", "--", "."], cancellationToken).ConfigureAwait(false) is null
            || await GitCommand.RunAsync(directory, ["commit", "--quiet", "--no-verify", "--no-gpg-sign", "--message=Initial commit"], hasName ? [] : s_canopy, cancellationToken).ConfigureAwait(false) is null
            ? failure
            : string.Empty;
    }

    private static void Undo(string? git, string? ignore)
    {
        try
        {
            if (ignore is not null)
            {
                File.Delete(ignore);
            }

            if (git is not null && Directory.Exists(git))
            {
                GitWorktrees.Delete(git);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
