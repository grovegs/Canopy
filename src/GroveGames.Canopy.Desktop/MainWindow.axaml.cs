using System.Collections.Immutable;
using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using GroveGames.Canopy.App;
using GroveGames.Canopy.App.Computers;
using GroveGames.Canopy.App.Games;
using GroveGames.Canopy.App.Motions;
using GroveGames.Canopy.App.Workspaces;
using GroveGames.Canopy.Desktop.Computers;
using GroveGames.Canopy.Desktop.Games;
using GroveGames.Canopy.Desktop.Settings;
using GroveGames.Canopy.Desktop.Updates;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Video;
using GroveGames.Canopy.Host.Workspaces;
using GroveGames.Canopy.Server;
using GroveGames.Canopy.Server.Tunnels;

namespace GroveGames.Canopy.Desktop;

public sealed partial class MainWindow : Window
{
    private const double TabsWheelStep = 50;

    private static readonly KeyModifiers s_commandKey = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    private readonly LocalWorkspaces _workspaces;
    private readonly PaneLayout _layout;
    private readonly WorkspacesPane _here;
    private readonly Dictionary<RemoteComputer, WorkspacesPane> _panes;
    private readonly RemoteAccess _access;
    private readonly RemoteComputers _computers;
    private readonly Updater _updater;
    private readonly VideoLibrary? _video;
    private readonly ComputersMenu _menu;
    private readonly Overlay _menuOverlay;
    private readonly Overlay _settingsOverlay;
    private readonly Overlay _connectOverlay;
    private readonly Overlay _confirmOverlay;
    private readonly Overlay _allowOverlay;
    private readonly SettingsPage _settingsPage;
    private readonly ConnectPage _connectPage;
    private readonly ComputerPage _computerPage;
    private readonly ConnectionBar _connection;
    private RemoteComputer? _computer;
    private TaskCompletionSource<bool>? _allowing;
    private Action? _confirmed;
    private AboutWindow? _about;
    private bool _isWaitingToClose;
    private bool _isClosing;

    private WorkspacesPane Shown => _computer is not null && _panes.TryGetValue(_computer, out var pane) ? pane : _here;

    internal MainWindow(ImmutableArray<IAgent> agents, ImmutableArray<IEngine> engines, Func<Project, GameLink?> createLink, string dataDirectory, IPEndPoint remoteEndPoint, Updater updater, VideoLibrary? video, TimeProvider timeProvider, string? directory, HttpClient? http = null)
    {
        ArgumentNullException.ThrowIfNull(createLink);
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentNullException.ThrowIfNull(updater);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _video = video;
        _workspaces = new LocalWorkspaces(agents, engines, createLink, dataDirectory, timeProvider, http);
        _layout = new PaneLayout(dataDirectory);
        var first = _workspaces.Restore(directory);
        _here = new WorkspacesPane(_workspaces, string.Empty, _layout, OpenLocalGame, _workspaces.FindProjectsAsync);
        _panes = [];
        var context = SynchronizationContext.Current ?? new SynchronizationContext();
        _access = new RemoteAccess(dataDirectory, ThisComputer.Name, remoteEndPoint, AllowDeviceAsync, connection => ServeAsync(connection, context), IPAddress.IsLoopback(remoteEndPoint.Address) ? null : new Tunnel(dataDirectory, timeProvider), timeProvider);
        _computers = new RemoteComputers(dataDirectory, ThisComputer.Name, _video, timeProvider);
        _updater = updater;
        _menu = new ComputersMenu();
        _settingsPage = new SettingsPage(_access, _updater, _video);
        _connectPage = new ConnectPage(_computers);
        _computerPage = new ComputerPage { IsVisible = false };
        _connection = new ConnectionBar(timeProvider);
        InitializeComponent();
        _menuOverlay = new Overlay(MenuPanel, MenuHost, OverlayKind.Menu);
        _settingsOverlay = new Overlay(SettingsPanel, SettingsHost, OverlayKind.Dialog);
        _connectOverlay = new Overlay(ConnectPanel, ConnectHost, OverlayKind.Dialog);
        _confirmOverlay = new Overlay(ConfirmPanel, ConfirmCard, OverlayKind.Dialog);
        _allowOverlay = new Overlay(AllowPanel, AllowCard, OverlayKind.Dialog);
        ConnectHost.Child = _connectPage;
        Pages.Children.AddRange([_here, _computerPage]);
        Dialogs.Children.Add(_here.Dialog);
        ConnectionHost.Child = _connection;
        _connection.LostChanged += ShowConnection;
        MenuHost.Child = _menu;
        SettingsHost.Child = _settingsPage;
        _workspaces.QuitAnswered += Quit;
        _here.ConfirmRequested += Confirm;
        _here.SelectionChanged += OnSelectionChanged;
        _here.StateChanged += ShowWaiting;
        ConfirmButton.Click += (_, _) => EndConfirm(true);
        CancelButton.Click += (_, _) => EndConfirm(false);
        NewTabButton.Click += (_, _) => Shown.Select(null);
        TabsScroller.SizeChanged += (_, _) => Shown.ShowSelectedTab();
        TabsScroller.AddHandler(PointerWheelChangedEvent, OnTabsWheel, RoutingStrategies.Tunnel);
        ComputerButton.Click += (_, _) => ShowMenu(!_menuOverlay.IsOpen);
        UpdateButton.Click += (_, _) => OfferUpdate();
        MenuPanel.PointerPressed += OnMenuPanelPressed;
        SettingsPanel.PointerPressed += OnSettingsPanelPressed;
        ConnectPanel.PointerPressed += OnConnectPanelPressed;
        ConfirmPanel.PointerPressed += OnConfirmPanelPressed;
        _menu.ComputerChosen += ShowComputer;
        _menu.AccessChosen += () => ShowSettings(SettingsSection.Devices);
        SettingsButton.Click += (_, _) => ShowSettings(SettingsSection.General);
        _menu.ConnectChosen += ShowConnect;
        _menu.RemoveChosen += computer => Confirm($"Remove {computer.Name}?", "Its tabs keep running there. To use it from here again you need a new link.", "Remove", () => RemoveComputer(computer), isLoss: true);
        _settingsPage.Closed += LeaveSettings;
        _settingsPage.UpdateChosen += OfferUpdate;
        _connectPage.Closed += () => _connectOverlay.Close();
        _connectPage.Connected += ShowComputer;
        _computerPage.RemoveRequested += RemoveComputer;
        AllowButton.Click += (_, _) => _allowing?.TrySetResult(true);
        RefuseButton.Click += (_, _) => _allowing?.TrySetResult(false);
        _access.Changed += () => Dispatcher.Post(ShowRemote);
        _computers.Changed += () => Dispatcher.Post(ShowRemote);
        _updater.Changed += () => Dispatcher.Post(ShowUpdate);
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);

        _here.Select(first);
        LeavePage();
        _computers.Start();
        _ = RestoreAccessAsync();
        ShowRemote();
        ShowUpdate();
    }

    internal void ShowAbout()
    {
        ShowMenu(false);

        if (_about is { } about)
        {
            about.Activate();
            return;
        }

        _about = new AboutWindow();
        _about.Closed += (_, _) => _about = null;
        _about.Show(this);
    }

    internal void ShowSettings(SettingsSection section)
    {
        OpenSettings();
        _settingsPage.Open(section);
    }

    internal void CheckForUpdates()
    {
        OpenSettings();
        _settingsPage.CheckForUpdates();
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

        if (_workspaces.IsQuitting || e.CloseReason == WindowCloseReason.OSShutdown || !_workspaces.All.Any(static workspace => workspace.State.IsStarted))
        {
            Quit(null, string.Empty);
            return;
        }

        var details = "The engines it opened close too. Your tabs come back next time.";

        if (_access.Tunnel == TunnelStatus.Ready && !_access.Devices.IsEmpty)
        {
            details += $"\n\nYour other devices have to be on the same network once before they find {ThisComputer.LabelInText} from outside again.";
        }

        Confirm("Quit Canopy?", _workspaces.All.Any(static workspace => workspace.State.IsWorking) ? $"An agent is still working and will stop. {details}" : details, "Quit", () => Quit(null, string.Empty));
        BringToFront();
    }

    private async Task ServeAsync(RemoteConnection connection, SynchronizationContext context)
    {
        if (_video is not null)
        {
            await _video.PrepareAsync(CancellationToken.None).ConfigureAwait(false);
        }

        await RemoteSession.RunAsync(connection, _workspaces, context).ConfigureAwait(false);
    }

    private void BringToFront()
    {
        WindowState = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
        Activate();
    }

    private async void Quit(LocalWorkspace? answered, string answer)
    {
        if (_isWaitingToClose)
        {
            return;
        }

        _isWaitingToClose = true;
        QuitPanel.IsVisible = true;
        var waiting = await _workspaces.QuitAsync(answered, answer);
        _isWaitingToClose = false;

        if (waiting is not null)
        {
            QuitPanel.IsVisible = false;
            LeaveSettings();
            LeavePage();
            _here.Select(waiting);
            BringToFront();
            return;
        }

        _isClosing = true;
        _connectPage.Stop();

        if (_updater.Status == UpdateStatus.Ready)
        {
            _access.LeaveTunnelOpen();
        }

        await Task.WhenAll(_access.DisposeAsync().AsTask(), _computers.DisposeAsync().AsTask(), _updater.DisposeAsync().AsTask());
        await _workspaces.DisposeAsync();
        Close();
    }

    private void Confirm(string text, string details, string label, Action confirmed, bool isLoss = false)
    {
        _confirmed = confirmed;
        ConfirmText.Text = text;
        ConfirmDetails.Text = details;
        ConfirmButton.Content = label;
        ConfirmButton.Classes.Set("accent", !isLoss);
        ConfirmButton.Classes.Set("danger", isLoss);
        ConfirmButton.IsDefault = !isLoss;
        _confirmOverlay.Open();
        (isLoss ? CancelButton : ConfirmButton).Focus();
    }

    private void EndConfirm(bool isConfirmed)
    {
        var confirmed = _confirmed;
        _confirmed = null;
        _confirmOverlay.Close();

        if (isConfirmed)
        {
            confirmed?.Invoke();
        }
    }

    private void ShowUpdate()
    {
        UpdateButton.IsVisible = _updater.Status != UpdateStatus.None;
        UpdateButton.IsEnabled = _updater.Status is not (UpdateStatus.Downloading or UpdateStatus.Ready);
        UpdateButton.Content = _updater.Status switch
        {
            UpdateStatus.Downloading => $"Updating… {_updater.Percent}%",
            UpdateStatus.Ready => "Restarting…",
            UpdateStatus.Failed => "Update failed",
            _ => "Update",
        };
        _settingsPage.Refresh();
    }

    private void OfferUpdate()
    {
        if (_updater.Release is not { } release)
        {
            return;
        }

        if (_updater.Status == UpdateStatus.Failed)
        {
            Confirm($"{ProductName.Value} could not update itself", $"You can download {release.Version} and install it over this one. Your tabs and chats stay.", "Open download page", () => OpenPage(release.Page));
        }
        else if (release.File is null)
        {
            Confirm($"{ProductName.Value} {release.Version} is available", "Download it and install it over this one. Your tabs and chats stay.", "Open download page", () => OpenPage(release.Page));
        }
        else
        {
            Confirm($"Update to {ProductName.Value} {release.Version}?", "It downloads the new version, closes and opens again with your tabs. An agent that is still working then stops.", "Update and restart", () => _ = UpdateAsync());
        }
    }

    private async Task UpdateAsync()
    {
        await _updater.DownloadAsync();

        if (_updater.Status == UpdateStatus.Ready)
        {
            Quit(null, string.Empty);
        }
    }

    private async void OpenPage(Uri page)
    {
        await Launcher.LaunchUriAsync(page);
    }

    private void ShowMenu(bool isShown)
    {
        _menuOverlay.Show(isShown);

        if (isShown)
        {
            _menu.Show(_computers.All, _computer);
        }
    }

    private void ShowComputer(RemoteComputer? computer)
    {
        if (computer is null)
        {
            LeavePage();
            return;
        }

        HidePages();
        _here.Show(false);
        _computer = computer;
        ShowRemote();
    }

    private void ShowConnect()
    {
        ShowMenu(false);
        _connectOverlay.Open();
        _connectPage.Open();
    }

    private void LeavePage()
    {
        HidePages();
        HideTabs();
        _here.Show(true);
        ShowRemote();
    }

    private void OpenSettings()
    {
        ShowMenu(false);
        _settingsOverlay.Open();
        SettingsPanel.Focus();
    }

    private void LeaveSettings()
    {
        _settingsOverlay.Close();
    }

    private void OnTabsWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.Delta.X != 0 || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        TabsScroller.Offset = new Vector(TabsScroller.Offset.X - (e.Delta.Y * TabsWheelStep), 0);
        e.Handled = true;
    }

    private void HideTabs()
    {
        _computer = null;
        _computerPage.IsVisible = false;
        _here.Show(false);

        foreach (var pane in _panes.Values)
        {
            pane.Show(false);
        }
    }

    private void HidePages()
    {
        ShowMenu(false);

        if (_connectOverlay.IsOpen)
        {
            _connectPage.Close();
        }
    }

    private void ShowRemote()
    {
        UpdatePanes();
        ComputerText.Text = _computer is null ? ThisComputer.Label : _computer.Name;
        AccessRing.IsVisible = _access.IsOn;
        ShowWaiting();
        ShowComputerTabs();

        if (_menuOverlay.IsOpen)
        {
            ShowMenu(true);
        }

        if (_settingsOverlay.IsOpen)
        {
            _settingsPage.Refresh();
        }
    }

    private void ShowWaiting()
    {
        WaitingDot.IsVisible = (_computer is not null && _workspaces.All.Any(static tab => tab.State.NeedsAnswer)) || _computers.All.Any(computer => computer != _computer && ComputerSummary.NeedsAnswer(computer));
    }

    private void ShowComputerTabs()
    {
        var isKnown = _computer is { Workspaces.IsKnown: true, Status: not RemoteComputerStatus.Removed };

        foreach (var (computer, pane) in _panes)
        {
            pane.Show(computer == _computer && isKnown);
        }

        _connection.Show(isKnown ? _computer : null);
        ShowConnection();
        var isReady = _computer is null || isKnown;
        _computerPage.IsVisible = _computer is not null && !isReady;
        TabsScroller.IsVisible = isReady;
        NewTabButton.IsVisible = isReady;
        TabsScroller.Content = Shown.Strip;

        if (_computer is not null)
        {
            _computerPage.Show(_computer);
        }

        Title = _computer is not null ? $"{_computer.Name} — {ProductName.Value}" : _here.Selected is { } workspace ? $"{workspace.Info.Name} — {ProductName.Value}" : ProductName.Value;
    }

    private void ShowConnection()
    {
        foreach (var (computer, pane) in _panes)
        {
            pane.SetLost(computer == _computer && _connection.IsLost ? computer : null);
        }

        ConnectionHost.IsVisible = Shown.Selected is null;
    }

    private void UpdatePanes()
    {
        foreach (var computer in _computers.All)
        {
            if (_panes.ContainsKey(computer))
            {
                continue;
            }

            var pane = new WorkspacesPane(computer.Workspaces, computer.Name, _layout);
            pane.ConfirmRequested += Confirm;
            pane.StateChanged += ShowWaiting;
            pane.SelectionChanged += ShowConnection;
            computer.Workspaces.Changed += ShowRemote;
            _panes.Add(computer, pane);
            Pages.Children.Add(pane);
            Dialogs.Children.Add(pane.Dialog);
        }

        foreach (var (computer, pane) in _panes)
        {
            if (!_computers.All.Contains(computer))
            {
                computer.Workspaces.Changed -= ShowRemote;
                _panes.Remove(computer);
                Pages.Children.Remove(pane);
                Dialogs.Children.Remove(pane.Dialog);
            }
        }
    }

    private void OnSelectionChanged()
    {
        _workspaces.SetSelected(_here.Selected);
        ShowRemote();
    }

    private async void RemoveComputer(RemoteComputer computer)
    {
        if (_computer == computer)
        {
            LeavePage();
        }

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
        }
    }

    private Task<bool> AllowDeviceAsync(string name, CancellationToken cancellationToken)
    {
        return Dispatcher.InvokeAsync(async () =>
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
            _allowOverlay.Open();

            AllowPanel.Focus();
            BringToFront();
            var isAllowed = await allowing.Task;
            _allowOverlay.Close();
            _allowing = null;
            return isAllowed;
        });
    }

    private static IGameView? OpenLocalGame(IWorkspace workspace)
    {
        return OperatingSystem.IsMacOS() && workspace is LocalWorkspace { Link: { } link } local && local.OpenLinkPlayer() is { } player ? new GameView(link, player) : null;
    }

    private void OnMenuPanelPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == MenuPanel)
        {
            ShowMenu(false);
        }
    }

    private void OnSettingsPanelPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == SettingsPanel)
        {
            LeaveSettings();
        }
    }

    private void OnConnectPanelPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == ConnectPanel)
        {
            _connectPage.Close();
        }
    }

    private void OnConfirmPanelPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == ConfirmPanel)
        {
            EndConfirm(false);
        }
    }

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _menuOverlay.IsOpen)
        {
            ShowMenu(false);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && _settingsOverlay.IsOpen && !_confirmOverlay.IsOpen && !_allowOverlay.IsOpen)
        {
            LeaveSettings();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.OemComma && e.KeyModifiers == s_commandKey)
        {
            ShowSettings(SettingsSection.General);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && _connectOverlay.IsOpen && !_allowOverlay.IsOpen)
        {
            _connectPage.Close();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && !_settingsOverlay.IsOpen && !_confirmOverlay.IsOpen && !_allowOverlay.IsOpen && (Shown.Dialog.Close() || Shown.CloseHistory()))
        {
            e.Handled = true;
            return;
        }

        if (_settingsOverlay.IsOpen || _confirmOverlay.IsOpen || _allowOverlay.IsOpen || Shown.Dialog.IsOpen || _connectOverlay.IsOpen || !TabsScroller.IsVisible || e.KeyModifiers != s_commandKey)
        {
            return;
        }

        e.Handled = Shown.HandleShortcut(e.Key);
    }
}
