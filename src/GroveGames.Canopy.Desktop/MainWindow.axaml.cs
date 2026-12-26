using System.Collections.Immutable;
using System.Net;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using GroveGames.Canopy.Desktop.Computers;
using GroveGames.Canopy.Desktop.Workspaces;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Desktop;

public sealed partial class MainWindow : Window
{
    private const int MaxRecent = 8;

    private readonly IAgent _agent;
    private readonly ImmutableArray<IEngine> _engines;
    private readonly Func<Project, GameLink?> _createLink;
    private readonly string _dataDirectory;
    private readonly TimeProvider _timeProvider;
    private readonly OpenTabsFile _file;
    private readonly GitWorktrees _worktrees;
    private readonly StartPane _start;
    private readonly List<WorkspaceTab> _tabs;
    private readonly List<string> _recent;
    private readonly RemoteAccess _access;
    private readonly RemoteComputers _computers;
    private readonly ComputersMenu _menu;
    private readonly AccessPage _accessPage;
    private readonly ConnectPage _connectPage;
    private readonly ComputerPage _computerPage;
    private WorkspaceTab? _selected;
    private RemoteComputer? _computer;
    private Control? _page;
    private TaskCompletionSource<bool>? _allowing;
    private Task _closeTask;
    private Action? _confirmed;
    private bool _isWaitingToClose;
    private bool _isQuitting;
    private bool _isClosing;

    public MainWindow(IAgent agent, ImmutableArray<IEngine> engines, Func<Project, GameLink?> createLink, string dataDirectory, IPEndPoint remoteEndPoint, TimeProvider timeProvider, string? directory)
    {
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentNullException.ThrowIfNull(createLink);
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _agent = agent;
        _engines = engines;
        _createLink = createLink;
        _dataDirectory = dataDirectory;
        _timeProvider = timeProvider;
        _file = new OpenTabsFile(dataDirectory);
        _worktrees = new GitWorktrees(dataDirectory);
        _start = new StartPane();
        _tabs = [];
        _closeTask = Task.CompletedTask;
        _access = new RemoteAccess(dataDirectory, ThisComputer.Name, remoteEndPoint, AllowDeviceAsync, timeProvider);
        _computers = new RemoteComputers(dataDirectory, ThisComputer.Name, timeProvider);
        _menu = new ComputersMenu();
        _accessPage = new AccessPage(_access) { IsVisible = false };
        _connectPage = new ConnectPage(_computers) { IsVisible = false };
        _computerPage = new ComputerPage { IsVisible = false };
        InitializeComponent();
        Pages.Children.AddRange([_start, _accessPage, _connectPage, _computerPage]);
        MenuHost.Child = _menu;
        _start.ProjectChosen += Open;
        _start.CopyRequested += OpenCopy;
        _start.SwitchRequested += project => Select(Find(project));
        ConfirmButton.Click += (_, _) => EndConfirm(true);
        CancelButton.Click += (_, _) => EndConfirm(false);
        NewTabButton.Click += (_, _) => Select(null);
        ComputerButton.Click += (_, _) => ShowMenu(!MenuPanel.IsVisible);
        MenuPanel.PointerPressed += OnMenuPanelPressed;
        _menu.ComputerChosen += ShowComputer;
        _menu.AccessChosen += () => ShowPage(_accessPage);
        _menu.ConnectChosen += () => ShowPage(_connectPage);
        _accessPage.Closed += LeavePage;
        _connectPage.Closed += LeavePage;
        _connectPage.Connected += ShowComputer;
        _computerPage.RemoveRequested += RemoveComputer;
        AllowButton.Click += (_, _) => _allowing?.TrySetResult(true);
        RefuseButton.Click += (_, _) => _allowing?.TrySetResult(false);
        _access.Changed += () => Dispatcher.UIThread.Post(ShowRemote);
        _computers.Changed += () => Dispatcher.UIThread.Post(ShowRemote);
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);

        var saved = _file.Load();
        _recent = [.. saved.Recent];
        Restore(saved, directory);
        _computers.Start();
        _ = RestoreAccessAsync();
        ShowRemote();
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);

        if (_isClosing || e.Cancel)
        {
            return;
        }

        e.Cancel = true;

        if (_isWaitingToClose)
        {
            return;
        }

        if (_isQuitting || e.CloseReason == WindowCloseReason.OSShutdown || !_tabs.Exists(tab => tab.View.IsStarted))
        {
            Quit(null, string.Empty);
            return;
        }

        var details = "The engines it opened close too. Your tabs come back next time.";
        Confirm("Quit Canopy?", _tabs.Exists(tab => tab.View.Chat.IsWorking) ? $"An agent is still working and will stop. {details}" : details, "Quit", () => Quit(null, string.Empty));
    }

    // An engine may ask something first. Its answer comes back here and quitting goes on.
    private async void Quit(WorkspaceTab? answered, string answer)
    {
        if (_isWaitingToClose)
        {
            return;
        }

        _isQuitting = true;
        _isWaitingToClose = true;
        await _closeTask;
        var results = await Task.WhenAll(_tabs.Select(tab => tab.View.CloseEngineAsync(tab == answered ? answer : string.Empty)));
        _isWaitingToClose = false;
        var waiting = Array.IndexOf(results, false);

        if (waiting >= 0)
        {
            Select(_tabs[waiting]);
            return;
        }

        _isClosing = true;
        _connectPage.Stop();
        await Task.WhenAll(_access.DisposeAsync().AsTask(), _computers.DisposeAsync().AsTask());
        await Task.WhenAll(_tabs.Select(tab => tab.View.DisposeAsync().AsTask()));
        Close();
    }

    private void Confirm(string text, string details, string label, Action confirmed)
    {
        _confirmed = confirmed;
        ConfirmText.Text = text;
        ConfirmDetails.Text = details;
        ConfirmButton.Content = label;
        ConfirmPanel.IsVisible = true;
        ConfirmButton.Focus();
    }

    private void EndConfirm(bool isConfirmed)
    {
        var confirmed = _confirmed;
        _confirmed = null;
        ConfirmPanel.IsVisible = false;

        if (isConfirmed)
        {
            confirmed?.Invoke();
        }
    }

    private void Restore(OpenTabs saved, string? directory)
    {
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
            Select(Find(project) ?? Add(project));
            return;
        }

        Select(_tabs.Count > 0 ? _tabs[Math.Clamp(saved.Selected, 0, _tabs.Count - 1)] : null);
    }

    private void Open(string directory)
    {
        var project = new Project(directory, _dataDirectory);

        if (Find(project) is not null)
        {
            _start.ShowAlreadyOpen(project);
            return;
        }

        Select(Add(project));
    }

    private async void OpenCopy(Project project)
    {
        _start.ShowProgress($"Copying {project.Name}…");
        var directory = await _worktrees.CreateAsync(project.Directory, CancellationToken.None);

        if (directory is null)
        {
            _start.ShowMessage("Canopy could not make a copy", "This needs a git repository with at least one commit.");
            return;
        }

        Select(Add(new Project(directory, _dataDirectory)));
    }

    private WorkspaceTab? Find(Project project)
    {
        return _tabs.Find(tab => tab.View.Project.Key == project.Key);
    }

    private WorkspaceTab Add(Project project)
    {
        var engine = _engines.FirstOrDefault(engine => engine.Supports(project.Directory));
        var view = new WorkspaceView(project, _agent, engine, _createLink(project), _timeProvider) { IsVisible = false };
        var tab = new WorkspaceTab(view);
        tab.Selected += Select;
        tab.CloseRequested += AskToClose;
        view.CloseRequested += (_, answer) => OnCloseAnswered(tab, answer);
        _tabs.Add(tab);
        Tabs.Children.Add(tab);
        Pages.Children.Add(view);
        _recent.Remove(project.Directory);
        _recent.Insert(0, project.Directory);

        if (_recent.Count > MaxRecent)
        {
            _recent.RemoveAt(MaxRecent);
        }

        return tab;
    }

    // No tab means the page for a new one.
    private void Select(WorkspaceTab? selected)
    {
        _selected = selected;
        _computer = null;
        HidePages();
        ShowRemote();

        foreach (var tab in _tabs)
        {
            tab.SetSelected(tab == selected);

            if (tab != selected)
            {
                tab.View.Hide();
            }
        }

        _start.IsVisible = selected is null;

        if (selected is null)
        {
            _start.ShowProjects([.. _recent.Where(Directory.Exists).Select(path => new Project(path, _dataDirectory))]);
        }
        else
        {
            selected.View.Show();
        }

        Title = selected is null ? "Canopy" : $"{selected.View.Project.Name} — Canopy";
        Save();
    }

    private void AskToClose(WorkspaceTab tab)
    {
        if (!tab.View.IsStarted)
        {
            CloseTab(tab, string.Empty);
            return;
        }

        var details = tab.View.Engine is { } engine ? $"{engine.Name} closes with it. The conversation is kept." : "The conversation is kept.";
        Confirm($"Close {tab.View.Title}?", tab.View.Chat.IsWorking ? $"The agent is still working and will stop. {details}" : details, "Close", () =>
        {
            _isQuitting = false;
            CloseTab(tab, string.Empty);
        });
    }

    private void OnCloseAnswered(WorkspaceTab tab, string answer)
    {
        if (_isQuitting)
        {
            Quit(tab, answer);
            return;
        }

        CloseTab(tab, answer);
    }

    private void CloseTab(WorkspaceTab tab, string answer)
    {
        if (_closeTask.IsCompleted && !_isWaitingToClose)
        {
            _closeTask = CloseTabAsync(tab, answer);
        }
    }

    private async Task CloseTabAsync(WorkspaceTab tab, string answer)
    {
        if (!await tab.View.CloseEngineAsync(answer))
        {
            Select(tab);
            return;
        }

        await tab.View.DisposeAsync();
        var index = _tabs.IndexOf(tab);
        _tabs.RemoveAt(index);
        Tabs.Children.Remove(tab);
        Pages.Children.Remove(tab.View);

        if (_selected == tab)
        {
            Select(_tabs.Count > 0 ? _tabs[Math.Min(index, _tabs.Count - 1)] : null);
        }

        Save();
        await _worktrees.RemoveIfUnchangedAsync(tab.View.Project.Directory, CancellationToken.None);
    }

    private void ShowMenu(bool isShown)
    {
        MenuPanel.IsVisible = isShown;

        if (isShown)
        {
            _menu.Show(_computers.All, _computer, _access.IsOn);
        }
    }

    private void ShowComputer(RemoteComputer? computer)
    {
        if (computer is null)
        {
            LeavePage();
            return;
        }

        _computer = computer;
        ShowPage(_computerPage);
        Title = $"{computer.Name} — Canopy";
    }

    // Covers the tab, which keeps running. The user comes back to it.
    private void ShowPage(Control page)
    {
        if (page != _computerPage)
        {
            _computer = null;
        }

        HidePages();
        _start.IsVisible = false;

        foreach (var tab in _tabs)
        {
            tab.SetSelected(false);
            tab.View.Hide();
        }

        _page = page;
        page.IsVisible = true;

        if (page == _accessPage)
        {
            _accessPage.Open();
        }
        else if (page == _connectPage)
        {
            _connectPage.Open();
        }

        ShowRemote();
    }

    private void LeavePage()
    {
        Select(_selected);
    }

    private void HidePages()
    {
        ShowMenu(false);

        if (_page == _connectPage)
        {
            _connectPage.Stop();
        }

        if (_page is { } page)
        {
            page.IsVisible = false;
            _page = null;
        }
    }

    private void ShowRemote()
    {
        var isHere = _computer is null;
        ComputerText.Text = isHere ? ThisComputer.Label : _computer!.Name;
        AccessDot.IsVisible = _access.IsOn;
        TabsScroller.IsVisible = isHere;
        NewTabButton.IsVisible = isHere;

        if (MenuPanel.IsVisible)
        {
            ShowMenu(true);
        }

        if (_page == _accessPage)
        {
            _accessPage.Refresh();
        }

        if (_computer is not null)
        {
            _computerPage.Show(_computer);
        }
    }

    private async void RemoveComputer(RemoteComputer computer)
    {
        LeavePage();
        await _computers.RemoveAsync(computer);
    }

    private async Task RestoreAccessAsync()
    {
        try
        {
            await _access.RestoreAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The menu shows that it is off, and turning it on says why.
        }
    }

    // Comes from any thread. Only a click allows, because Enter could be meant for the chat.
    private Task<bool> AllowDeviceAsync(string name, CancellationToken cancellationToken)
    {
        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (_allowing is not null)
            {
                return false;
            }

            var allowing = new TaskCompletionSource<bool>();
            _allowing = allowing;
            using var registration = cancellationToken.Register(() => allowing.TrySetResult(false));
            AllowText.Text = $"Allow “{name}”?";
            AllowDetails.Text = $"It opened your link and wants to use {ThisComputer.LabelInText}. It can then do everything your agents can do here.";
            AllowPanel.IsVisible = true;
            RefuseButton.Focus();
            var isAllowed = await allowing.Task;
            AllowPanel.IsVisible = false;
            _allowing = null;
            return isAllowed;
        });
    }

    private void OnMenuPanelPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == MenuPanel)
        {
            ShowMenu(false);
        }
    }

    private void Save()
    {
        _file.Save(new OpenTabs([.. _tabs.Select(tab => tab.View.Project.Directory)], [.. _recent], _selected is null ? 0 : _tabs.IndexOf(_selected)));
    }

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && MenuPanel.IsVisible)
        {
            ShowMenu(false);
            e.Handled = true;
            return;
        }

        if (ConfirmPanel.IsVisible || AllowPanel.IsVisible || _computer is not null || e.KeyModifiers != (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control))
        {
            return;
        }

        if (e.Key == Key.T)
        {
            Select(null);
        }
        else if (e.Key == Key.W && _selected is not null)
        {
            AskToClose(_selected);
        }
        else if (e.Key is >= Key.D1 and <= Key.D9 && e.Key - Key.D1 < _tabs.Count)
        {
            Select(_tabs[e.Key - Key.D1]);
        }
        else
        {
            return;
        }

        e.Handled = true;
    }
}
