namespace GroveGames.Canopy.Host.Projects;

public sealed class GitWorktrees
{
    internal const string FolderName = "worktrees";
    private const string RemovedFolder = ".removed";
    private const string RemovedMark = ".done";
    private const string BranchPrefix = "canopy/";
    private const string RefPrefix = "refs/canopy/";
    private const string RepositoryMode = "160000";
    private const long MaxAdded = 1024L * 1024 * 1024;
    private const string GitFolder = ".git";
    private const string HeadFile = "HEAD";
    private const string ConfigFile = "config";
    private const string CommonFolderFile = "commondir";

    private static readonly TimeSpan s_fetchTime = TimeSpan.FromSeconds(10);
    private static readonly string[] s_unfinished = ["MERGE_HEAD", "CHERRY_PICK_HEAD", "REVERT_HEAD", "BISECT_LOG", "rebase-merge", "rebase-apply"];

    private readonly string _root;
    private readonly SideFiles _sideFiles;
    private readonly TimeProvider _timeProvider;

    public GitWorktrees(string dataDirectory, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _root = Path.Combine(dataDirectory, FolderName);
        _sideFiles = new SideFiles(_root);
        _timeProvider = timeProvider;
    }

    public async Task<bool> CanBranchAsync(string directory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return await GitCommand.RunAsync(directory, ["rev-parse", "--show-prefix"], cancellationToken).ConfigureAwait(false) is { } prefix
            && await GitCommand.RunAsync(directory, ["rev-parse", "--verify", "--quiet", "HEAD:" + prefix.TrimEnd('/')], cancellationToken).ConfigureAwait(false) is not null;
    }

    public Task<string> DescribeProblemAsync(string directory, CancellationToken cancellationToken)
    {
        return DescribeProblemAsync(directory, "git", cancellationToken);
    }

    internal async Task<string> DescribeProblemAsync(string directory, string program, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(program);

        if (await CanBranchAsync(directory, cancellationToken).ConfigureAwait(false))
        {
            return string.Empty;
        }

        if (!await GitCommand.CanRunAsync(program, cancellationToken).ConfigureAwait(false))
        {
            return "Several tabs on one project need git, and git is not installed. " + (OperatingSystem.IsMacOS() ? "Run \"xcode-select --install\" in Terminal, then try again."
                : OperatingSystem.IsWindows() ? "Install it from git-scm.com, then start Canopy again."
                : "Install it with your package manager, then try again.");
        }

        if (ReadRepository(directory) is null)
        {
            return "Several tabs on one project need a git repository, and this project has none.";
        }

        if (await GitCommand.RunAsync(directory, ["rev-parse", "--show-prefix"], cancellationToken).ConfigureAwait(false) is null)
        {
            return "Git cannot read the repository of this project. Run \"git status\" in its folder to see why.";
        }

        const string NotCommitted = "Several tabs on one project start from its last commit, and this project is not committed yet.";
        return await GitRepository.CanCreateAsync(directory, cancellationToken).ConfigureAwait(false) ? NotCommitted : NotCommitted + " Ask the agent to commit it, then try again.";
    }

    public Task<int> CountChangesAsync(string directory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return CountAsync(directory, ["status", "--porcelain", "--untracked-files=all"], cancellationToken);
    }

    public Task<int> CountSavedChangesAsync(string directory, string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(id);

        return CountAsync(directory, ["diff", "--name-only", "--no-renames", RefPrefix + id + "^", RefPrefix + id], cancellationToken);
    }

    public Task<int> CountCommitsAsync(string directory, string branch, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(branch);

        return CountAsync(directory, ["rev-list", "refs/heads/" + branch, "--not", "--exclude=" + branch, "--branches", "--remotes"], cancellationToken);
    }

    public async Task<Worktree?> CreateAsync(string directory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        if (await FindNewestAsync(directory, cancellationToken).ConfigureAwait(false) is not { } start)
        {
            return null;
        }

        var worktree = await AddAsync(directory, string.Empty, start, cancellationToken).ConfigureAwait(false);

        if (worktree is { } added
            && await GitCommand.RunAsync(directory, ["rev-parse", "--show-toplevel"], cancellationToken).ConfigureAwait(false) is { } top
            && await SideFiles.ListAsync(top, cancellationToken).ConfigureAwait(false) is { } ignored)
        {
            SideFiles.CopySettings(top, added.Folder, ignored);
        }

        return worktree;
    }

    public async Task<Worktree?> RestoreAsync(string directory, string id, string branch, bool hasChanges, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(branch);

        var saved = await GitCommand.RunAsync(directory, ["rev-parse", "--verify", "--quiet", RefPrefix + id], cancellationToken).ConfigureAwait(false);

        if (saved is null)
        {
            hasChanges = false;
            saved = await GitCommand.RunAsync(directory, ["rev-parse", "--verify", "--quiet", "refs/heads/" + branch], cancellationToken).ConfigureAwait(false);
        }

        if (saved is null)
        {
            return null;
        }

        var tip = await GitCommand.RunAsync(directory, ["rev-parse", "--verify", "--quiet", hasChanges ? saved + "^" : saved], cancellationToken).ConfigureAwait(false);

        if (tip is null || await AddAsync(directory, branch, tip, cancellationToken).ConfigureAwait(false) is not { } worktree)
        {
            return null;
        }

        if (!hasChanges)
        {
            return worktree;
        }

        var head = await GitCommand.RunAsync(worktree.Folder, ["rev-parse", "HEAD"], cancellationToken).ConfigureAwait(false);

        if (head == tip)
        {
            if (await GitCommand.RunAsync(worktree.Folder, ["restore", "--source=" + saved, "--worktree", "--", ":/"], cancellationToken).ConfigureAwait(false) is null)
            {
                await GitCommand.RunAsync(directory, ["worktree", "remove", "--force", worktree.Folder], CancellationToken.None).ConfigureAwait(false);
                return null;
            }
        }
        else if (await GitCommand.RunAsync(worktree.Folder, ["cherry-pick", "--no-commit", saved], cancellationToken).ConfigureAwait(false) is not null)
        {
            await GitCommand.RunAsync(worktree.Folder, ["reset", "-q"], cancellationToken).ConfigureAwait(false);
        }

        return worktree;
    }

    public async Task<SavedWork?> SaveAsync(string folder, string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(id);

        if (!IsOwn(folder)
            || await GitCommand.RunAsync(folder, ["rev-parse", "--absolute-git-dir"], cancellationToken).ConfigureAwait(false) is not { } git
            || s_unfinished.Any(name => Path.Exists(Path.Combine(git, name)))
            || await GitCommand.RunAsync(folder, ["ls-files", "--unmerged"], cancellationToken).ConfigureAwait(false) is not ""
            || await GitCommand.ListAsync(folder, ["ls-files", "-v", "-z"], [], cancellationToken).ConfigureAwait(false) is not { } tracked
            || tracked.Any(static line => line[0] == 'S' || char.IsLower(line[0]))
            || await FindBranchAsync(folder, cancellationToken).ConfigureAwait(false) is not { } branch
            || await RecordAsync(folder, git, id, cancellationToken).ConfigureAwait(false) is not { } hasChanges)
        {
            return null;
        }

        var commits = await CountCommitsAsync(folder, branch, cancellationToken).ConfigureAwait(false);
        return new SavedWork(branch, hasChanges, commits > 0);
    }

    public async Task<bool> RemoveAsync(string directory, string folder, string looseFolder, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(looseFolder);

        if (!IsOwn(folder) || await SideFiles.ListAsync(folder, cancellationToken).ConfigureAwait(false) is not { } ignored)
        {
            return false;
        }

        var removed = Path.Combine(_root, RemovedFolder, Guid.NewGuid().ToString("N"));

        try
        {
            PrivateFiles.CreateDirectory(Path.GetDirectoryName(removed)!);
            Directory.Move(folder, removed);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        await GitCommand.RunAsync(directory, ["worktree", "remove", "--force", folder], cancellationToken).ConfigureAwait(false);

        try
        {
            SideFiles.KeepLoose(removed, looseFolder, ignored);
            _sideFiles.Keep(GetKey(directory), Path.GetFileName(folder), removed, ignored);
            Directory.Move(removed, removed + RemovedMark);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        return true;
    }

    public async Task DeleteBranchAsync(string directory, string id, string branch, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(branch);

        await GitCommand.RunAsync(directory, ["update-ref", "-d", RefPrefix + id], cancellationToken).ConfigureAwait(false);

        if (IsOwnBranch(branch))
        {
            await GitCommand.RunAsync(directory, ["branch", "-D", branch], cancellationToken).ConfigureAwait(false);
        }
    }

    public void FindRemoved()
    {
        var removed = Path.Combine(_root, RemovedFolder);

        if (!Directory.Exists(removed))
        {
            return;
        }

        foreach (var folder in Directory.GetDirectories(removed).Where(static folder => !folder.EndsWith(RemovedMark, StringComparison.Ordinal)))
        {
            try
            {
                Directory.Move(folder, folder + RemovedMark);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    public void DropSideFiles(IEnumerable<string> listed)
    {
        ArgumentNullException.ThrowIfNull(listed);

        try
        {
            _sideFiles.Drop(listed.Select(GetKey).ToHashSet(), Path.Combine(_root, RemovedFolder), RemovedMark);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void EmptyRemoved(CancellationToken cancellationToken)
    {
        var removed = Path.Combine(_root, RemovedFolder);

        if (!Directory.Exists(removed))
        {
            return;
        }

        foreach (var folder in Directory.GetDirectories(removed, "*" + RemovedMark))
        {
            try
            {
                Delete(folder, cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    public static bool IsOwnBranch(string branch)
    {
        ArgumentNullException.ThrowIfNull(branch);

        return branch.StartsWith(BranchPrefix, StringComparison.Ordinal);
    }

    public bool IsOwn(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        return Path.GetDirectoryName(Project.Resolve(folder)) == Project.Resolve(_root);
    }

    public bool IsInside(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return Project.Resolve(directory).StartsWith(Project.Resolve(_root) + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    public async Task<ProjectTab?> AdoptAsync(string directory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        if (await GitCommand.RunAsync(directory, ["rev-parse", "--show-toplevel"], cancellationToken).ConfigureAwait(false) is not { } top
            || !IsOwn(top)
            || await GitCommand.RunAsync(directory, ["rev-parse", "--show-prefix"], cancellationToken).ConfigureAwait(false) is not { } prefix
            || await GitCommand.RunAsync(directory, ["rev-parse", "--path-format=absolute", "--git-common-dir"], cancellationToken).ConfigureAwait(false) is not { } common
            || Path.GetFileName(common) != GitFolder
            || ReadBranch(directory) is not { } branch)
        {
            return null;
        }

        return new ProjectTab(Guid.NewGuid().ToString("N"), Combine(Path.GetDirectoryName(common)!, prefix), Project.Resolve(top), Project.Resolve(directory), branch, string.Empty, false, default);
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

    public static string? ReadRepository(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        try
        {
            if (FindGitFolder(directory) is not { } git)
            {
                return null;
            }

            var link = Path.Combine(git, CommonFolderFile);
            var common = Path.TrimEndingDirectorySeparator(Path.GetFullPath(File.Exists(link) ? Path.Combine(git, File.ReadAllText(link).Trim()) : git));
            var folder = Path.GetFileName(common) == GitFolder ? Path.GetDirectoryName(common) : common;
            return ReadOriginName(Path.Combine(common, ConfigFile)) ?? TrimGitSuffix(Path.GetFileName(folder) ?? string.Empty);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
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

    private static string? ReadOriginName(string config)
    {
        if (!File.Exists(config))
        {
            return null;
        }

        var isOrigin = false;

        foreach (var line in File.ReadLines(config))
        {
            var text = line.Trim();

            if (text.StartsWith('['))
            {
                isOrigin = text == "[remote \"origin\"]";
            }
            else if (isOrigin && text.Split('=', 2, StringSplitOptions.TrimEntries) is ["url", var url])
            {
                var path = url.Trim('"').TrimEnd('/', '\\');
                var name = TrimGitSuffix(path[(path.LastIndexOfAny(['/', '\\', ':']) + 1)..]);
                return name.Length > 0 ? name : null;
            }
        }

        return null;
    }

    private static string TrimGitSuffix(string name)
    {
        return name.EndsWith(GitFolder, StringComparison.Ordinal) ? name[..^GitFolder.Length] : name;
    }

    private static async Task<int> CountAsync(string directory, string[] arguments, CancellationToken cancellationToken)
    {
        var output = await GitCommand.RunAsync(directory, arguments, cancellationToken).ConfigureAwait(false);
        return string.IsNullOrEmpty(output) ? 0 : output.AsSpan().Count('\n') + 1;
    }

    private async Task<string?> FindNewestAsync(string directory, CancellationToken cancellationToken)
    {
        if (await GitCommand.RunAsync(directory, ["rev-parse", "--verify", "--quiet", "HEAD"], cancellationToken).ConfigureAwait(false) is not { } head)
        {
            return null;
        }

        if (await GitCommand.RunAsync(directory, ["rev-parse", "--verify", "--quiet", "@{upstream}"], cancellationToken).ConfigureAwait(false) is null)
        {
            return head;
        }

        using var limit = new CancellationTokenSource(s_fetchTime, _timeProvider);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);

        try
        {
            await GitCommand.RunAsync(directory, ["fetch", "--quiet"], timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }

        return await GitCommand.RunAsync(directory, ["merge-base", "--is-ancestor", "HEAD", "@{upstream}"], cancellationToken).ConfigureAwait(false) is null
            ? head
            : await GitCommand.RunAsync(directory, ["rev-parse", "--verify", "--quiet", "@{upstream}"], cancellationToken).ConfigureAwait(false) ?? head;
    }

    private async Task<Worktree?> AddAsync(string directory, string branch, string start, CancellationToken cancellationToken)
    {
        if (await GitCommand.RunAsync(directory, ["rev-parse", "--show-prefix"], cancellationToken).ConfigureAwait(false) is not { } prefix)
        {
            return null;
        }

        PrivateFiles.CreateDirectory(_root);
        var key = GetKey(directory);
        var folder = FindFolder(directory, key);
        var isAdded = false;

        if (branch.Length > 0)
        {
            var isKnown = await GitCommand.RunAsync(directory, ["rev-parse", "--verify", "--quiet", "refs/heads/" + branch], cancellationToken).ConfigureAwait(false) is not null;
            string[] arguments = isKnown ? ["worktree", "add", folder, branch] : ["worktree", "add", "-b", branch, folder, start];
            isAdded = await GitCommand.RunAsync(directory, arguments, cancellationToken).ConfigureAwait(false) is not null;
        }

        if (!isAdded)
        {
            branch = await CreateBranchNameAsync(directory, cancellationToken).ConfigureAwait(false);

            if (await GitCommand.RunAsync(directory, ["worktree", "add", "-b", branch, folder, start], cancellationToken).ConfigureAwait(false) is null)
            {
                return null;
            }
        }

        try
        {
            _sideFiles.Return(key, folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        return new Worktree(Project.Resolve(folder), Combine(folder, prefix), branch);
    }

    private string FindFolder(string directory, string key)
    {
        if (_sideFiles.FindPlace(key) is { } place && Path.Combine(_root, place) is var kept && !Path.Exists(kept))
        {
            return kept;
        }

        var name = Path.GetFileName(Project.Resolve(directory));

        for (var number = 1; ; number++)
        {
            var folder = Path.Combine(_root, $"{name}-{number}");

            if (!Path.Exists(folder))
            {
                return folder;
            }
        }
    }

    private static async Task<string> CreateBranchNameAsync(string directory, CancellationToken cancellationToken)
    {
        var name = string.Concat(Path.GetFileName(Project.Resolve(directory)).Select(static character => char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '-')).Trim('-');

        for (var number = 1; ; number++)
        {
            var branch = $"{BranchPrefix}{(name.Length > 0 ? name : "game")}-{number}";

            if (await GitCommand.RunAsync(directory, ["rev-parse", "--verify", "--quiet", "refs/heads/" + branch], cancellationToken).ConfigureAwait(false) is null)
            {
                return branch;
            }
        }
    }

    private static async Task<string?> FindBranchAsync(string folder, CancellationToken cancellationToken)
    {
        if (await GitCommand.RunAsync(folder, ["symbolic-ref", "--quiet", "--short", "HEAD"], cancellationToken).ConfigureAwait(false) is { } branch)
        {
            return branch;
        }

        var name = await CreateBranchNameAsync(folder, cancellationToken).ConfigureAwait(false);
        return await GitCommand.RunAsync(folder, ["switch", "--quiet", "--create", name], cancellationToken).ConfigureAwait(false) is null ? null : name;
    }

    private static async Task<bool?> RecordAsync(string folder, string git, string id, CancellationToken cancellationToken)
    {
        if (await GitCommand.ListAsync(folder, ["ls-files", "--others", "--exclude-standard", "-z"], [], cancellationToken).ConfigureAwait(false) is not { } added
            || added.Sum(path => new FileInfo(Path.Combine(folder, path)) is { Exists: true } file ? file.Length : 0) > MaxAdded)
        {
            return null;
        }

        var index = Path.Combine(git, "canopy-index");
        KeyValuePair<string, string>[] environment =
        [
            new("GIT_INDEX_FILE", index),
            new("GIT_AUTHOR_NAME", "Canopy"),
            new("GIT_AUTHOR_EMAIL", "canopy@localhost"),
            new("GIT_COMMITTER_NAME", "Canopy"),
            new("GIT_COMMITTER_EMAIL", "canopy@localhost"),
        ];

        try
        {
            File.Copy(Path.Combine(git, "index"), index, overwrite: true);

            if (await GitCommand.RunAsync(folder, ["add", "--all"], environment, cancellationToken).ConfigureAwait(false) is null
                || await GitCommand.ListAsync(folder, ["ls-files", "--stage", "-z"], environment, cancellationToken).ConfigureAwait(false) is not { } files
                || files.Any(file => file.StartsWith(RepositoryMode, StringComparison.Ordinal) && Path.Exists(Path.Combine(folder, file[(file.IndexOf('\t') + 1)..], GitFolder)))
                || await GitCommand.RunAsync(folder, ["write-tree"], environment, cancellationToken).ConfigureAwait(false) is not { } tree
                || await GitCommand.RunAsync(folder, ["rev-parse", "HEAD"], cancellationToken).ConfigureAwait(false) is not { } head
                || await GitCommand.RunAsync(folder, ["rev-parse", "HEAD^{tree}"], cancellationToken).ConfigureAwait(false) is not { } headTree)
            {
                return null;
            }

            var hasChanges = tree != headTree;
            var commit = hasChanges ? await GitCommand.RunAsync(folder, ["commit-tree", tree, "-p", head, "-m", "Not committed when the tab was closed"], environment, cancellationToken).ConfigureAwait(false) : head;

            if (commit is null
                || await GitCommand.RunAsync(folder, ["update-ref", RefPrefix + id, commit], cancellationToken).ConfigureAwait(false) is null
                || await GitCommand.RunAsync(folder, ["diff", "--quiet", commit], environment, cancellationToken).ConfigureAwait(false) is null
                || await GitCommand.RunAsync(folder, ["ls-files", "--others", "--exclude-standard"], environment, cancellationToken).ConfigureAwait(false) is not "")
            {
                return null;
            }

            return hasChanges;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            File.Delete(index);
        }
    }

    private static string GetKey(string directory)
    {
        return Project.CreateKey(Project.Resolve(directory));
    }

    private static string Combine(string folder, string prefix)
    {
        return Project.Resolve(Path.Combine(folder, prefix));
    }

    internal static void Delete(string folder, CancellationToken cancellationToken = default)
    {
        Exception? problem = null;

        foreach (var entry in new DirectoryInfo(folder).GetFileSystemInfos())
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                if (entry is DirectoryInfo && !entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    Delete(entry.FullName, cancellationToken);
                    continue;
                }

                if (OperatingSystem.IsWindows() && entry is FileInfo)
                {
                    entry.Attributes = FileAttributes.Normal;
                }

                entry.Delete();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                problem ??= exception;
            }
        }

        if (problem is not null)
        {
            throw new IOException(problem.Message, problem);
        }

        Directory.Delete(folder);
    }
}
