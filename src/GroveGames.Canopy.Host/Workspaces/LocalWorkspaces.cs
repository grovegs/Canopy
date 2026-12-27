using System.Collections.Immutable;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Workspaces;

// The tabs of this computer. They come back after a restart.
public sealed class LocalWorkspaces : IWorkspaces, IAsyncDisposable
{
    private const int MaxRecent = 50;

    private readonly ImmutableArray<IAgent> _agents;
    private readonly ImmutableArray<IEngine> _engines;
    private readonly Func<Project, GameLink?> _createLink;
    private readonly string _dataDirectory;
    private readonly TimeProvider _timeProvider;
    private readonly OpenTabsFile _file;
    private readonly GameSizes _sizes;
    private readonly GitWorktrees _worktrees;
    private readonly List<LocalWorkspace> _all;
    private readonly List<string> _recent;
    private Task<bool> _closeTask;
    private int _selected;
    private bool _isWaitingToClose;
    private bool _isQuitting;

    public IReadOnlyList<IWorkspace> All => _all;
    public ImmutableArray<RecentProject> Recent => [.. _recent.Where(Directory.Exists).Select(CreateRecent)];
    public ImmutableArray<GameSize> Sizes => _sizes.All;
    public bool IsQuitting => _isQuitting;

    public event Action? Changed;

    // The user answered what an engine asked while Canopy was quitting, which can now go on.
    public event Action<LocalWorkspace, string>? QuitAnswered;

    public LocalWorkspaces(ImmutableArray<IAgent> agents, ImmutableArray<IEngine> engines, Func<Project, GameLink?> createLink, string dataDirectory, TimeProvider timeProvider)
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
        _worktrees = new GitWorktrees(dataDirectory);
        _all = [];
        _recent = [];
        _closeTask = Task.FromResult(true);
    }

    // Opens the tabs of last time and returns the one to show. A directory opens on top of them.
    public IWorkspace? Restore(string? directory)
    {
        var saved = _file.Load();
        _recent.AddRange(saved.Recent);

        foreach (var path in saved.Directories)
        {
            if (Directory.Exists(path))
            {
                Add(new Project(path, _dataDirectory));
            }
        }

        if (directory is not null)
        {
            var project = new Project(directory, _dataDirectory);
            return Find(project) ?? Add(project);
        }

        return _all.Count > 0 ? _all[Math.Clamp(saved.Selected, 0, _all.Count - 1)] : null;
    }

    public void SetSelected(IWorkspace? workspace)
    {
        _selected = workspace is null ? 0 : _all.FindIndex(candidate => candidate == workspace);
        Save();
    }

    public Task<WorkspaceOpenResult> OpenAsync(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        var project = new Project(directory, _dataDirectory);

        if (Find(project) is { } open)
        {
            return Task.FromResult(new WorkspaceOpenResult(WorkspaceOpenStatus.AlreadyOpen, open.Info.Id));
        }

        return Task.FromResult(new WorkspaceOpenResult(WorkspaceOpenStatus.Opened, Add(project).Info.Id));
    }

    public async Task<WorkspaceOpenResult> OpenCopyAsync(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        var copy = await _worktrees.CreateAsync(directory, CancellationToken.None);

        if (copy is null)
        {
            return default;
        }

        var project = new Project(copy, _dataDirectory);
        _sizes.Choose(project.Key, _sizes.GetChosen(new Project(directory, _dataDirectory).Key));
        return new WorkspaceOpenResult(WorkspaceOpenStatus.Opened, Add(project).Info.Id);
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
        return _all.Find(candidate => candidate == workspace) is { } open ? CloseAsync(open, string.Empty) : Task.FromResult(true);
    }

    // Closes every engine. Returns the first tab that asks something, or null when Canopy can go.
    public async Task<IWorkspace?> QuitAsync(LocalWorkspace? answered, string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        _isQuitting = true;
        _isWaitingToClose = true;
        await _closeTask;
        var workspaces = _all.ToArray();
        var results = await Task.WhenAll(workspaces.Select(workspace => workspace.CloseEngineAsync(workspace == answered ? answer : string.Empty)));
        _isWaitingToClose = false;
        var waiting = Array.IndexOf(results, false);
        return waiting < 0 ? null : workspaces[waiting];
    }

    public async ValueTask DisposeAsync()
    {
        await Task.WhenAll(_all.Select(static workspace => workspace.DisposeAsync().AsTask()));
    }

    private LocalWorkspace? Find(Project project)
    {
        return _all.Find(workspace => workspace.Project.Key == project.Key);
    }

    private IEngine? FindEngine(string directory)
    {
        return _engines.FirstOrDefault(engine => engine.Supports(directory));
    }

    private RecentProject CreateRecent(string directory)
    {
        var project = new Project(directory, _dataDirectory);
        var engine = FindEngine(project.Directory);
        return new RecentProject(project.Name, project.Directory, engine?.Name ?? string.Empty, engine?.Icon ?? string.Empty);
    }

    private LocalWorkspace Add(Project project)
    {
        var engine = FindEngine(project.Directory);

        // A window with a link would wait for a game to connect to it.
        var link = engine?.GetStream(project.Directory) is null ? _createLink(project) : null;
        var workspace = new LocalWorkspace(project, _agents, engine, link, _sizes, _timeProvider);
        workspace.CloseRequested += OnCloseAnswered;
        _all.Add(workspace);
        _recent.Remove(project.Directory);
        _recent.Insert(0, project.Directory);

        if (_recent.Count > MaxRecent)
        {
            _recent.RemoveAt(MaxRecent);
        }

        Changed?.Invoke();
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
        Changed?.Invoke();
        Save();
        await _worktrees.RemoveIfUnchangedAsync(workspace.Project.Directory, CancellationToken.None);
        return true;
    }

    private void Save()
    {
        _file.Save(new OpenTabs([.. _all.Select(static workspace => workspace.Project.Directory)], [.. _recent], Math.Clamp(_selected, 0, Math.Max(0, _all.Count - 1))));
    }
}
