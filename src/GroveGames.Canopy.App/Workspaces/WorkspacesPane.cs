using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using GroveGames.Canopy.App.Games;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Workspaces;

internal sealed class WorkspacesPane : Panel
{
    private readonly IWorkspaces _workspaces;
    private readonly PaneLayout _layout;
    private readonly string _computerName;
    private readonly Func<IWorkspace, IGameView?>? _openLocalGame;
    private readonly Func<string, CancellationToken, Task<ImmutableArray<RecentProject>>>? _findProjects;
    private readonly StartPane _start;
    private readonly StartDialog _dialog;
    private readonly StackPanel _strip;
    private readonly List<WorkspaceTab> _tabs;
    private WorkspaceTab? _selected;
    private ulong? _awaited;
    private bool _isShown;
    private bool _isHeld;
    private RemoteComputer? _lost;

    public Control Strip => _strip;
    public StartDialog Dialog => _dialog;
    public bool IsHistoryOpen => _isShown && _selected?.View.IsHistoryOpen == true;
    public IWorkspace? Selected => _selected?.View.Workspace;

    public event Action? SelectionChanged;
    public event Action? StateChanged;
    public event Action? SelectedClosed;
    public event Action? CloseStarted;

    public event Action<string, string, string, Action, bool>? ConfirmRequested;
    public event Action<IWorkspace>? RenameRequested;

    public WorkspacesPane(IWorkspaces workspaces, string computerName, PaneLayout layout, Func<IWorkspace, IGameView?>? openLocalGame = null, Func<string, CancellationToken, Task<ImmutableArray<RecentProject>>>? findProjects = null)
    {
        ArgumentNullException.ThrowIfNull(workspaces);
        ArgumentNullException.ThrowIfNull(computerName);
        ArgumentNullException.ThrowIfNull(layout);

        _workspaces = workspaces;
        _layout = layout;
        _computerName = computerName;
        _openLocalGame = openLocalGame;
        _findProjects = findProjects;
        _start = new StartPane(computerName, layout.IsTouch);
        _dialog = new StartDialog(layout.IsTouch);
        _strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        _tabs = [];
        IsVisible = false;
        Children.Add(_start);
        _start.ProjectChosen += Open;
        _start.FolderChosen += Find;
        _start.TabChosen += Reopen;
        _start.DeleteRequested += tab => AskToDelete(tab.Id, tab.Title);
        _start.RemoveRequested += AskToRemove;
        _dialog.ProjectChosen += Open;
        _dialog.SetupRequested += SetUp;
        _dialog.SwitchRequested += id => Select(Find(id));
        workspaces.Changed += ShowTabs;
        ShowTabs();
    }

    public void Show(bool isShown)
    {
        if (_isShown == isShown)
        {
            return;
        }

        _isShown = isShown;
        IsVisible = isShown;

        if (_isHeld && !isShown)
        {
            _isHeld = false;
            ShowTabs();
        }

        Select(_selected);
    }

    public void Hold()
    {
        _isHeld = _isShown;
    }

    public void SetLost(RemoteComputer? lost)
    {
        _lost = lost;
        _start.IsEnabled = lost is null;

        foreach (var tab in _tabs)
        {
            tab.View.SetLost(lost);
        }
    }

    public void Select(IWorkspace? workspace)
    {
        Select(workspace is null ? null : Find(workspace.Info.Id));
    }

    public void ShowSelectedTab()
    {
        Dispatcher.UIThread.Post(() => _selected?.BringIntoView(), DispatcherPriority.Loaded);
    }

    public bool CloseHistory()
    {
        return _isShown && _selected?.View.CloseHistory() == true;
    }

    public bool HandleShortcut(Key key)
    {
        if (key == Key.T)
        {
            Select((WorkspaceTab?)null);
        }
        else if (key == Key.W && _selected is not null)
        {
            AskToClose(_selected);
        }
        else if (key is >= Key.D1 and <= Key.D9 && key - Key.D1 < _tabs.Count)
        {
            Select(_tabs[key - Key.D1]);
        }
        else
        {
            return false;
        }

        return true;
    }

    private void Select(WorkspaceTab? selected)
    {
        _selected = selected;

        foreach (var tab in _tabs)
        {
            tab.SetSelected(tab == selected);

            if (tab != selected || !_isShown)
            {
                tab.View.Hide();
            }
        }

        _dialog.Hide();
        _start.IsVisible = selected is null;
        _start.SetOpening(null);

        if (selected is null)
        {
            _start.ShowProjects(_workspaces.Recent);
        }
        else if (_isShown)
        {
            selected.View.Show();
        }

        ShowSelectedTab();
        SelectionChanged?.Invoke();
    }

    private WorkspaceTab? Find(ulong id)
    {
        return _tabs.Find(tab => tab.View.Workspace.Info.Id == id);
    }

    private void ShowTabs()
    {
        if (_isHeld)
        {
            return;
        }

        if (_isShown && _layout.IsTouch && _selected is not null && !_workspaces.All.Contains(_selected.View.Workspace))
        {
            SelectedClosed?.Invoke();

            if (_isHeld || !_isShown)
            {
                return;
            }
        }

        var index = _selected is null ? 0 : _tabs.IndexOf(_selected);

        foreach (var tab in _tabs.ToArray())
        {
            if (!_workspaces.All.Contains(tab.View.Workspace))
            {
                _tabs.Remove(tab);
                _strip.Children.Remove(tab);
                Children.Remove(tab.View);
                tab.View.Hide();
            }
        }

        foreach (var workspace in _workspaces.All)
        {
            if (!_tabs.Exists(tab => tab.View.Workspace == workspace))
            {
                Add(workspace);
            }
        }

        if (_awaited is { } awaited && Find(awaited) is { } opened)
        {
            _awaited = null;
            Select(opened);
        }
        else if (_selected is not null && !_tabs.Contains(_selected))
        {
            Select(_tabs.Count > 0 && !_layout.IsTouch ? _tabs[Math.Min(index, _tabs.Count - 1)] : null);
        }
        else if (_selected is null)
        {
            _start.ShowProjects(_workspaces.Recent);
        }
    }

    private void Add(IWorkspace workspace)
    {
        var tab = new WorkspaceTab(new WorkspaceView(workspace, _workspaces, _layout, _openLocalGame) { IsVisible = false });
        tab.Selected += Select;
        tab.CloseRequested += AskToClose;
        tab.SizeChanged += (_, _) =>
        {
            if (tab == _selected)
            {
                ShowSelectedTab();
            }
        };
        tab.View.RenameRequested += () => Rename(tab);
        tab.View.SetupRequested += () => AskToSetUp(tab.View);
        tab.View.DeleteRequested += () => AskToDelete(workspace.Info.TabId, workspace.State.Title);
        workspace.StateChanged += () => StateChanged?.Invoke();
        tab.View.SetLost(_lost);
        _tabs.Add(tab);
        _strip.Children.Add(tab);
        Children.Add(tab.View);
    }

    private async void Open(RecentProject project)
    {
        var opening = _workspaces.OpenAsync(project.Directory);

        if (!opening.IsCompleted)
        {
            _start.SetOpening(project.Directory);
        }

        var result = await opening;

        if (result.Status == WorkspaceOpenStatus.AlreadyOpen)
        {
            _start.SetOpening(null);
            _dialog.ShowAlreadyOpen(project, result.Id, result.Reason, result.CanCreateRepository);
            return;
        }

        ShowOpened(result, $"{project.Name} did not open", "Its folder is gone, or the connection is lost.");
    }

    private async void Find(string directory)
    {
        var found = _findProjects is null ? [] : await _findProjects(directory, CancellationToken.None);

        if (!_start.IsVisible)
        {
            return;
        }

        if (found.Length == 1)
        {
            Open(found[0]);
            return;
        }

        _dialog.ShowFound(directory, found);
    }

    private void AskToSetUp(WorkspaceView view)
    {
        ConfirmRequested?.Invoke($"Set up git for {view.Workspace.Info.Name}?", $"{GitSetup.Benefit} {GitSetup.Details}", "Set up", () => SetUp(view), false);
    }

    private async void SetUp(WorkspaceView view)
    {
        view.SetSettingUp(true);
        var problem = await CreateRepositoryAsync(view.Workspace.Info.Directory);
        view.SetSettingUp(false);

        if (problem.Length > 0)
        {
            ConfirmRequested?.Invoke("Git was not set up", problem, "Try again", () => SetUp(view), false);
        }
    }

    private async void SetUp(RecentProject project)
    {
        _dialog.ShowSettingUp();
        var problem = await CreateRepositoryAsync(project.Directory);

        if (!_dialog.IsOpen)
        {
            return;
        }

        if (problem.Length > 0)
        {
            _dialog.ShowMessage("Git was not set up", problem);
            return;
        }

        _dialog.ShowMessage("Git is set up", $"{project.Name} can have several tabs now.");
    }

    private async Task<string> CreateRepositoryAsync(string directory)
    {
        return await _workspaces.CreateRepositoryAsync(directory) ?? $"The connection is lost, or {_computerName} needs a newer Canopy.";
    }

    private async void Reopen(RecentTab tab)
    {
        _start.SetOpening(tab.Id);
        ShowOpened(await _workspaces.ReopenAsync(tab.Id), $"{tab.Title} did not open", "Its project is gone, or the connection is lost. Nothing was deleted.");
    }

    private void AskToRemove(RecentProject project)
    {
        if (project.IsOpen)
        {
            _dialog.ShowMessage($"{project.Name} is open", "Close its tabs first. Then you can remove it from the list.");
            return;
        }

        var place = _computerName.Length > 0 ? $" on {_computerName}" : string.Empty;
        ConfirmRequested?.Invoke($"Remove {project.Name} from the list?", $"The project folder, its tabs and their chats are not deleted. They are back when you add the project again{place}.", "Remove", () => Remove(project), false);
    }

    private async void Remove(RecentProject project)
    {
        if (!await _workspaces.RemoveFromListAsync(project.Directory))
        {
            _dialog.ShowMessage($"{project.Name} is still in the list", _computerName.Length > 0 ? $"The connection is lost, or {_computerName} needs a newer Canopy." : "It has an open tab. Close that first.");
        }
    }

    private async void AskToDelete(string tabId, string title)
    {
        var details = await _workspaces.DescribeWorkAsync(tabId);
        ConfirmRequested?.Invoke($"Delete {title}?", details.Length > 0 ? details : "Its changes and this chat will be deleted. You cannot get them back.", "Delete", () => Delete(tabId), true);
    }

    private async void Delete(string tabId)
    {
        if (await _workspaces.DeleteAsync(tabId))
        {
            return;
        }

        if (_workspaces.All.FirstOrDefault(workspace => workspace.Info.TabId == tabId) is { } open)
        {
            Select(open);
        }
    }

    private void ShowOpened(WorkspaceOpenResult result, string failure, string reason)
    {
        if (result.Status == WorkspaceOpenStatus.Failed)
        {
            _start.SetOpening(null);
            _dialog.ShowMessage(failure, result.Reason.Length > 0 ? result.Reason : reason);
        }
        else if (Find(result.Id) is { } tab)
        {
            Select(tab);
        }
        else
        {
            _awaited = result.Id;
        }
    }

    private void Rename(WorkspaceTab tab)
    {
        if (_layout.IsTouch)
        {
            RenameRequested?.Invoke(tab.View.Workspace);
            return;
        }

        tab.StartRename();
    }

    private void AskToClose(WorkspaceTab tab)
    {
        var workspace = tab.View.Workspace;
        var state = workspace.State;

        if (!state.IsWorking)
        {
            Close(workspace);
            return;
        }

        ConfirmRequested?.Invoke($"Close {state.Title}?", "The agent is still working and will stop. Its changes and the chat are kept.", "Stop and close", () => Close(workspace), false);
    }

    private async void Close(IWorkspace workspace)
    {
        var view = Find(workspace.Info.Id)?.View;
        view?.SetClosing(true);
        var closing = _workspaces.CloseAsync(workspace);

        if (_layout.IsTouch)
        {
            CloseStarted?.Invoke();
        }

        if (await closing)
        {
            return;
        }

        view?.SetClosing(false);

        if (!_layout.IsTouch)
        {
            Select(workspace);
        }
    }
}
