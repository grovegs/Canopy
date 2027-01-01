using System.Collections.Immutable;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Workspaces;

public sealed class LocalWorkspaces : IWorkspaces, IAsyncDisposable
{
    private const int MaxRecent = 50;
    private const string ClosedFolder = "tabs";
    private const string LooseFolder = "loose";

    private static readonly TimeSpan s_downloadTime = TimeSpan.FromSeconds(20);

    private readonly ImmutableArray<IAgent> _agents;
    private readonly ImmutableArray<IEngine> _engines;
    private readonly Func<Project, GameLink?> _createLink;
    private readonly string _dataDirectory;
    private readonly TimeProvider _timeProvider;
    private readonly OpenTabsFile _file;
    private readonly GameSizes _sizes;
    private readonly GitWorktrees _worktrees;
    private readonly ProjectTabs _tabs;
    private readonly IgnoreTemplates _ignoreTemplates;
    private readonly SemaphoreSlim _gate;
    private readonly HashSet<string> _deleting;
    private readonly Lock _emptyLock;
    private readonly CancellationTokenSource _closing;
    private readonly List<LocalWorkspace> _all;
    private readonly List<string> _recent;
    private Task<bool> _closeTask;
    private Task _tidyTask;
    private Task _emptyTask;
    private int _selected;
    private bool _isWaitingToClose;
    private bool _isQuitting;

    public IReadOnlyList<IWorkspace> All => _all;
    public ImmutableArray<RecentProject> Recent => [.. _recent.Where(Directory.Exists).Select(CreateRecent)];
    public ImmutableArray<GameSize> Sizes => _sizes.All;
    public bool IsQuitting => _isQuitting;

    public event Action? Changed;

    public event Action<LocalWorkspace, string>? QuitAnswered;

    public LocalWorkspaces(ImmutableArray<IAgent> agents, ImmutableArray<IEngine> engines, Func<Project, GameLink?> createLink, string dataDirectory, TimeProvider timeProvider, HttpClient? http = null)
    {
        ArgumentNullException.ThrowIfNull(createLink);
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _agents = agents;
        _engines = engines;
        _createLink = createLink;
        _dataDirectory = dataDirectory;
        _timeProvider = timeProvider;
        _file = new OpenTabsFile(dataDirectory);
        _sizes = new GameSizes(dataDirectory);
        _worktrees = new GitWorktrees(dataDirectory, timeProvider);
        _tabs = new ProjectTabs(dataDirectory);
        _ignoreTemplates = new IgnoreTemplates(http ?? new HttpClient { Timeout = s_downloadTime });
        _gate = new SemaphoreSlim(1, 1);
        _deleting = [];
        _emptyLock = new Lock();
        _closing = new CancellationTokenSource();
        _all = [];
        _recent = [];
        _closeTask = Task.FromResult(true);
        _tidyTask = Task.CompletedTask;
        _emptyTask = Task.CompletedTask;
    }

    public IWorkspace? Restore(string? directory)
    {
        var saved = _file.Load();
        _recent.AddRange(saved.Recent);

        foreach (var path in saved.Directories)
        {
            if (Directory.Exists(path))
            {
                Add(path);
            }
        }

        RememberOldChats();
        _tidyTask = TidyAsync();

        if (directory is not null)
        {
            var project = new Project(directory, _dataDirectory);
            return Find(project) ?? Add(project.Directory);
        }

        return _all.Count > 0 ? _all[Math.Clamp(saved.Selected, 0, _all.Count - 1)] : null;
    }

    public void SetSelected(IWorkspace? workspace)
    {
        _selected = workspace is null ? 0 : _all.FindIndex(candidate => candidate == workspace);
        Save();
    }

    public async Task<ImmutableArray<RecentProject>> FindProjectsAsync(string directory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        var found = await ProjectSearch.FindAsync(Project.Resolve(directory), path => FindEngine(path) is not null, cancellationToken);
        return [.. found.Select(CreateRecent)];
    }

    public async Task<WorkspaceOpenResult> OpenAsync(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        var source = new Project(directory, _dataDirectory);
        await _gate.WaitAsync();

        try
        {
            if (_worktrees.IsInside(source.Directory))
            {
                return Find(source) is { } copy ? AlreadyOpen(copy) : await OpenOldCopyAsync(source);
            }

            if (!await _worktrees.CanBranchAsync(source.Directory, CancellationToken.None))
            {
                return Find(source) is { } open
                    ? AlreadyOpen(open, await _worktrees.DescribeProblemAsync(source.Directory, CancellationToken.None), await GitRepository.CanCreateAsync(source.Directory, CancellationToken.None))
                    : Opened(Add(source.Directory));
            }

            if (await _worktrees.CreateAsync(source.Directory, CancellationToken.None) is not { } worktree)
            {
                return default;
            }

            var tab = new ProjectTab(Guid.NewGuid().ToString("N"), source.Directory, worktree.Folder, worktree.Directory, worktree.Branch, string.Empty, false, _timeProvider.GetUtcNow());
            var project = new Project(worktree.Directory, _dataDirectory);
            PutOldDataAside(project);
            _sizes.Choose(project.Key, _sizes.GetChosen(source.Key));
            CopyFiles(source.AgentSettingsPath, project.AgentSettingsPath);
            FreePlace(worktree);
            _tabs.Set(tab);
            var changes = await _worktrees.CountChangesAsync(source.Directory, CancellationToken.None);
            return Opened(Add(worktree.Directory, changes == 0 ? string.Empty : $"{Describe(changes, "changed file")} in the project folder {(changes == 1 ? "is" : "are")} not committed, so this tab starts without {(changes == 1 ? "it" : "them")}."));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<WorkspaceOpenResult> ReopenAsync(string tabId)
    {
        ArgumentException.ThrowIfNullOrEmpty(tabId);

        await _gate.WaitAsync();

        try
        {
            if (_tabs.Find(tabId) is not { } tab)
            {
                return default;
            }

            if (tab.Folder.Length > 0 || !tab.HasBranch)
            {
                return !Directory.Exists(tab.Directory) ? default : FindOpen(tab) is { } open ? AlreadyOpen(open) : Opened(Add(tab.Directory));
            }

            if (!Directory.Exists(tab.Project))
            {
                return default;
            }

            if (await _worktrees.RestoreAsync(tab.Project, tab.Id, tab.Branch, tab.HasChanges, CancellationToken.None) is not { } worktree)
            {
                return new WorkspaceOpenResult(WorkspaceOpenStatus.Failed, 0, await _worktrees.DescribeProblemAsync(tab.Project, CancellationToken.None));
            }

            var project = new Project(worktree.Directory, _dataDirectory);
            var closed = GetClosedFolder(tab.Id);
            SideFiles.ReturnLoose(Path.Combine(closed, LooseFolder), worktree.Folder);
            PutOldDataAside(project);
            TryMove(closed, project.DataDirectory);
            _sizes.Choose(project.Key, _sizes.GetChosen(new Project(tab.Project, _dataDirectory).Key));
            FreePlace(worktree);
            _tabs.Set(tab.Open(worktree));
            return Opened(Add(worktree.Directory));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> DeleteAsync(string tabId)
    {
        ArgumentException.ThrowIfNullOrEmpty(tabId);

        if (_tabs.Find(tabId) is not { HasBranch: true } tab)
        {
            return false;
        }

        if (FindOpen(tab) is { } workspace)
        {
            _isQuitting = false;
            _deleting.Add(tabId);

            if (await CloseAsync(workspace, string.Empty))
            {
                await _tidyTask;
                return _tabs.Find(tabId) is null;
            }

            if (!workspace.State.IsAsking)
            {
                _deleting.Remove(tabId);
            }

            return false;
        }

        await _gate.WaitAsync();

        try
        {
            return _tabs.Find(tabId) is { } closed && FindOpen(closed) is null && await DeleteNowAsync(closed);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> RemoveFromListAsync(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        await _tidyTask;
        await _gate.WaitAsync();

        try
        {
            if (IsOpen(directory) || !_recent.Remove(directory))
            {
                return false;
            }

            Save();
            _worktrees.DropSideFiles(_recent.Where(Directory.Exists));
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke();
        EmptyRemoved();
        return true;
    }

    public async Task<string?> CreateRepositoryAsync(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        var project = new Project(directory, _dataDirectory);
        await _gate.WaitAsync();

        try
        {
            if (await GitRepository.CanCreateAsync(project.Directory, CancellationToken.None))
            {
                var templates = _engines.Where(engine => engine.Supports(project.Directory)).Select(engine => engine.GetIgnoreTemplate(project.Directory));

                if (await GitRepository.CreateAsync(project.Directory, token => _ignoreTemplates.GetAsync(templates, token), CancellationToken.None) is { Length: > 0 } problem)
                {
                    return problem;
                }
            }
            else if (await _worktrees.DescribeProblemAsync(project.Directory, CancellationToken.None) is { Length: > 0 } reason)
            {
                return reason;
            }
        }
        finally
        {
            _gate.Release();
        }

        foreach (var workspace in _all)
        {
            workspace.ShowRepository();
        }

        return string.Empty;
    }

    public async Task<string> DescribeWorkAsync(string tabId)
    {
        ArgumentException.ThrowIfNullOrEmpty(tabId);

        if (_tabs.Find(tabId) is not { HasBranch: true } tab || !Directory.Exists(tab.Project))
        {
            return string.Empty;
        }

        var isHere = Directory.Exists(tab.Folder);
        var branch = isHere ? GitWorktrees.ReadBranch(tab.Folder) ?? tab.Branch : tab.Branch;
        var changes = isHere ? await _worktrees.CountChangesAsync(tab.Folder, CancellationToken.None) : tab.HasChanges ? await _worktrees.CountSavedChangesAsync(tab.Project, tab.Id, CancellationToken.None) : 0;
        var commits = GitWorktrees.IsOwnBranch(branch) ? await _worktrees.CountCommitsAsync(tab.Project, branch, CancellationToken.None) : 0;
        var parts = new List<string>();

        if (changes > 0)
        {
            parts.Add(Describe(changes, "changed file"));
        }

        if (commits > 0)
        {
            parts.Add(Describe(commits, "commit") + " that exist" + (commits == 1 ? "s" : string.Empty) + " nowhere else");
        }

        parts.Add("this chat");
        var list = parts.Count == 1 ? "This chat" : string.Join(", ", parts[..^1]) + " and " + parts[^1];
        var rest = GitWorktrees.IsOwnBranch(branch) ? "If the branch is on GitHub, that copy stays." : $"The branch {branch} stays.";
        return $"{list} will be deleted. You cannot get {(parts.Count == 1 ? "it" : "them")} back. {rest}";
    }

    public void AddSize(GameSize size)
    {
        if (size.IsValid && _sizes.Add(size))
        {
            Changed?.Invoke();
        }
    }

    public void RemoveSize(GameSize size)
    {
        foreach (var workspace in _all)
        {
            if (workspace.State.Size == size)
            {
                workspace.Resize(default);
            }
        }

        if (_sizes.Remove(size))
        {
            Changed?.Invoke();
        }
    }

    public Task<bool> CloseAsync(IWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        _isQuitting = false;
        _deleting.Remove(workspace.Info.TabId);
        return _all.Find(candidate => candidate == workspace) is { } open ? CloseAsync(open, string.Empty) : Task.FromResult(true);
    }

    public async Task<IWorkspace?> QuitAsync(LocalWorkspace? answered, string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        _isQuitting = true;
        _deleting.Clear();
        _isWaitingToClose = true;
        await _closeTask;
        var workspaces = _all.ToArray();
        var results = await Task.WhenAll(workspaces.Select(workspace => workspace.CloseEngineAsync(workspace == answered ? answer : string.Empty)));
        _isWaitingToClose = false;
        var waiting = Array.IndexOf(results, false);

        if (waiting < 0)
        {
            return null;
        }

        for (var i = 0; i < results.Length; i++)
        {
            if (results[i])
            {
                workspaces[i].ShowClosed();
            }
        }

        return workspaces[waiting];
    }

    public async ValueTask DisposeAsync()
    {
        await _closing.CancelAsync();
        await Task.WhenAll(_all.Select(static workspace => workspace.DisposeAsync().AsTask()));
        await _tidyTask;
        Task emptying;

        lock (_emptyLock)
        {
            emptying = _emptyTask;
        }

        await emptying;
    }

    private void EmptyRemoved()
    {
        lock (_emptyLock)
        {
            _emptyTask = EmptyAsync(_emptyTask);
        }

        async Task EmptyAsync(Task earlier)
        {
            await earlier.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

            try
            {
                _worktrees.EmptyRemoved(_closing.Token);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private LocalWorkspace? Find(Project project)
    {
        return _all.Find(workspace => workspace.Project.Key == project.Key);
    }

    private IEngine? FindEngine(string directory)
    {
        return _engines.FirstOrDefault(engine => engine.Supports(directory));
    }

    private LocalWorkspace? FindOpen(ProjectTab tab)
    {
        return _all.Find(workspace => workspace.Project.Directory == tab.Directory);
    }

    private static WorkspaceOpenResult AlreadyOpen(LocalWorkspace workspace, string reason = "", bool canCreateRepository = false)
    {
        return new WorkspaceOpenResult(WorkspaceOpenStatus.AlreadyOpen, workspace.Info.Id, reason, canCreateRepository);
    }

    private static WorkspaceOpenResult Opened(LocalWorkspace workspace)
    {
        return new WorkspaceOpenResult(WorkspaceOpenStatus.Opened, workspace.Info.Id);
    }

    private static string Describe(int count, string noun)
    {
        return count == 1 ? $"1 {noun}" : $"{count} {noun}s";
    }

    private RecentProject CreateRecent(string directory)
    {
        var project = new Project(directory, _dataDirectory);
        var engine = FindEngine(project.Directory);
        var tabs = _tabs.All.Where(tab => tab.Project == project.Directory && FindOpen(tab) is null)
            .OrderByDescending(static tab => tab.ChangedAt)
            .Select(static tab => new RecentTab(tab.Id, tab.Title, tab.ChangedAt, tab.HasBranch, tab.HasBranch && tab.Folder.Length > 0));
        return new RecentProject(project.Name, project.Directory, engine?.Name ?? string.Empty, engine?.Icon ?? string.Empty, [.. tabs], IsOpen(project.Directory));
    }

    private bool IsOpen(string project)
    {
        return _all.Exists(workspace => workspace.Project.Directory == project || _tabs.FindByDirectory(workspace.Project.Directory)?.Project == project);
    }

    private async Task<WorkspaceOpenResult> OpenOldCopyAsync(Project copy)
    {
        if (!Directory.Exists(copy.Directory))
        {
            return default;
        }

        if (_tabs.FindByDirectory(copy.Directory) is null && await _worktrees.AdoptAsync(copy.Directory, CancellationToken.None) is { } adopted)
        {
            _tabs.Set(adopted);
        }

        _recent.Remove(copy.Directory);
        return Opened(Add(copy.Directory));
    }

    private void RememberOldChats()
    {
        foreach (var directory in _recent.Where(Directory.Exists))
        {
            var project = new Project(directory, _dataDirectory);

            if (_tabs.FindByDirectory(project.Directory) is not null || _worktrees.IsInside(project.Directory) || !File.Exists(project.ChatPath) || GitWorktrees.ReadRepository(project.Directory) is null)
            {
                continue;
            }

            var chat = new ChatLog(project.ChatPath);
            chat.Load();

            if (chat.Title.Length > 0)
            {
                _tabs.Set(new ProjectTab(Guid.NewGuid().ToString("N"), project.Directory, string.Empty, project.Directory, string.Empty, chat.Title, false, File.GetLastWriteTimeUtc(project.ChatPath)));
            }
        }
    }

    private LocalWorkspace Add(string directory, string notice = "")
    {
        var tab = _tabs.FindByDirectory(Project.Resolve(directory)) is { HasBranch: true } branched ? branched : null;
        var source = tab is null ? null : new Project(tab.Project, _dataDirectory);
        var project = new Project(directory, _dataDirectory, source?.Name);
        var engine = FindEngine(project.Directory);
        var link = engine?.GetStream(project.Directory) is null or ILinkedStream ? _createLink(project) : null;
        var workspace = new LocalWorkspace(project, _agents, engine, link, _sizes, _timeProvider, tab?.Id ?? string.Empty, notice);
        workspace.CloseRequested += OnCloseAnswered;
        _all.Add(workspace);
        var recent = source?.Directory ?? project.Directory;
        _recent.Remove(recent);
        _recent.Insert(0, recent);

        if (_recent.Count > MaxRecent)
        {
            _recent.RemoveAt(MaxRecent);
        }

        Changed?.Invoke();
        Save();
        return workspace;
    }

    private void OnCloseAnswered(LocalWorkspace workspace, string answer)
    {
        if (_isQuitting)
        {
            QuitAnswered?.Invoke(workspace, answer);
            return;
        }

        _ = CloseAsync(workspace, answer);
    }

    private Task<bool> CloseAsync(LocalWorkspace workspace, string answer)
    {
        if (_closeTask.IsCompleted && !_isWaitingToClose)
        {
            _closeTask = CloseNowAsync(workspace, answer);
            return _closeTask;
        }

        return Task.FromResult(false);
    }

    private async Task<bool> CloseNowAsync(LocalWorkspace workspace, string answer)
    {
        if (!await workspace.CloseEngineAsync(answer))
        {
            return false;
        }

        await workspace.DisposeAsync();
        _all.Remove(workspace);
        var tab = _tabs.FindByDirectory(workspace.Project.Directory);
        var isDeleting = tab is not null && _deleting.Remove(tab.Id);

        if (tab is not null)
        {
            tab = tab.Rename(workspace.HasChat ? workspace.State.Title : string.Empty, _timeProvider.GetUtcNow());

            if (tab.HasBranch || workspace.HasChat)
            {
                _tabs.Set(tab);
            }
            else
            {
                _tabs.Remove(tab.Id);
            }
        }
        else if (workspace.HasChat && GitWorktrees.ReadRepository(workspace.Project.Directory) is not null)
        {
            RememberOldChats();
        }

        Changed?.Invoke();
        Save();

        if (tab is { HasBranch: true })
        {
            _tidyTask = PutAwayAsync(_tidyTask, tab, isDeleting);
        }

        return true;
    }

    private async Task PutAwayAsync(Task earlier, ProjectTab tab, bool isDeleting)
    {
        await earlier;
        await _gate.WaitAsync();

        try
        {
            if (FindOpen(tab) is not null)
            {
                return;
            }

            if (Directory.Exists(tab.Folder))
            {
                KeepChoices(tab);
            }

            if (isDeleting)
            {
                await DeleteNowAsync(tab);
            }
            else
            {
                await PutAwayAsync(tab);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
        finally
        {
            _gate.Release();
        }

        EmptyRemoved();
    }

    private async Task PutAwayAsync(ProjectTab tab)
    {
        if (await _worktrees.SaveAsync(tab.Folder, tab.Id, CancellationToken.None) is not { } work)
        {
            return;
        }

        _tabs.Set(tab.Save(work));

        if (!await RemoveFolderAsync(tab))
        {
            return;
        }

        var closed = tab.Save(work).PutAway();

        if (work.IsEmpty && tab.Title.Length == 0 && !Directory.Exists(Path.Combine(GetClosedFolder(tab.Id), "recovered")))
        {
            await ForgetAsync(closed);
        }
        else
        {
            _tabs.Set(closed);
        }

        Changed?.Invoke();
    }

    private async Task<bool> DeleteNowAsync(ProjectTab tab)
    {
        if (tab.Folder.Length > 0 && Directory.Exists(tab.Folder))
        {
            var branch = GitWorktrees.ReadBranch(tab.Folder) ?? tab.Branch;

            if (!await RemoveFolderAsync(tab))
            {
                return false;
            }

            if (branch != tab.Branch)
            {
                await _worktrees.DeleteBranchAsync(tab.Project, tab.Id, branch, CancellationToken.None);
            }
        }

        await ForgetAsync(tab);
        Changed?.Invoke();
        EmptyRemoved();
        return true;
    }

    private async Task ForgetAsync(ProjectTab tab)
    {
        await _worktrees.DeleteBranchAsync(tab.Project, tab.Id, tab.Branch, CancellationToken.None);
        _tabs.Remove(tab.Id);
        var closed = GetClosedFolder(tab.Id);

        try
        {
            if (Directory.Exists(closed))
            {
                Directory.Delete(closed, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private async Task<bool> RemoveFolderAsync(ProjectTab tab)
    {
        var data = new Project(tab.Directory, _dataDirectory).DataDirectory;
        var closed = GetClosedFolder(tab.Id);

        if (!TryMove(data, closed))
        {
            return false;
        }

        if (await _worktrees.RemoveAsync(tab.Project, tab.Folder, Path.Combine(closed, LooseFolder), CancellationToken.None))
        {
            return true;
        }

        TryMove(closed, data);
        return false;
    }

    private async Task TidyAsync()
    {
        await _gate.WaitAsync();

        try
        {
            _worktrees.FindRemoved();
            _worktrees.DropSideFiles(_recent.Where(Directory.Exists));

            foreach (var tab in _tabs.All)
            {
                if (!tab.HasBranch || tab.Folder.Length == 0 || FindOpen(tab) is not null)
                {
                    continue;
                }

                if (Directory.Exists(tab.Folder))
                {
                    await PutAwayAsync(tab);
                }
                else
                {
                    _tabs.Set(tab.PutAway());
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
        finally
        {
            _gate.Release();
        }

        EmptyRemoved();
    }

    private void FreePlace(Worktree worktree)
    {
        foreach (var tab in _tabs.All.Where(tab => tab.Folder == worktree.Folder))
        {
            _tabs.Set(tab.PutAway());
        }
    }

    private void KeepChoices(ProjectTab tab)
    {
        var project = new Project(tab.Directory, _dataDirectory);
        var source = new Project(tab.Project, _dataDirectory);
        _sizes.Choose(source.Key, _sizes.GetChosen(project.Key));
        CopyFiles(project.AgentSettingsPath, source.AgentSettingsPath);
    }

    private void PutOldDataAside(Project project)
    {
        TryMove(project.DataDirectory, GetClosedFolder("old-" + Guid.NewGuid().ToString("N")));
    }

    private string GetClosedFolder(string tabId)
    {
        return Path.Combine(_dataDirectory, ClosedFolder, tabId);
    }

    private static void CopyFiles(string from, string to)
    {
        if (!Directory.Exists(from))
        {
            return;
        }

        PrivateFiles.CreateDirectory(to);

        foreach (var path in Directory.EnumerateFiles(from))
        {
            try
            {
                File.Copy(path, Path.Combine(to, Path.GetFileName(path)), overwrite: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static bool TryMove(string from, string to)
    {
        try
        {
            if (Directory.Exists(from))
            {
                PrivateFiles.CreateDirectory(Path.GetDirectoryName(to)!);
                Directory.Move(from, to);
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void Save()
    {
        _file.Save(new OpenTabs([.. _all.Select(static workspace => workspace.Project.Directory)], [.. _recent], Math.Clamp(_selected, 0, Math.Max(0, _all.Count - 1))));
    }
}
