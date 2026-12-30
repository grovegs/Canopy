using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GroveGames.Canopy.App.Computers;
using GroveGames.Canopy.App.Examples;
using GroveGames.Canopy.App.Workspaces;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Mobile;

public sealed partial class MobileView : UserControl
{
    private const double HomeIndicatorOverlap = 12;
    private const double MinWidthForBoth = 640;
    private const double MinHeightForBoth = 480;
    private const double EdgeWidth = 28;
    private const double HeaderHeight = 56;
    private const double SwipeLength = 80;
    private const int FirstFrames = 2;
    private static readonly TimeSpan s_longAway = TimeSpan.FromSeconds(10);

    private readonly RemoteComputers _computers;
    private readonly TimeProvider _timeProvider;
    private readonly PaneLayout _layout;
    private readonly AgentConsent _consent;
    private readonly SettingsPage _settings;
    private readonly HomePage _home;
    private readonly ComputersSheet _sheet;
    private readonly ConnectionBar _connection;
    private readonly string _shownPath;
    private readonly ConnectPage _connectPage;
    private readonly ComputerPage _computerPage;
    private readonly Dictionary<RemoteComputer, WorkspacesPane> _panes;
    private string _shownId;
    private RemoteComputer? _computer;
    private IWorkspace? _workspace;
    private IWorkspace? _renamed;
    private ExampleWorkspaces? _examples;
    private WorkspacesPane? _examplePane;
    private Action? _confirmed;
    private TopLevel? _top;
    private DateTimeOffset _leftAt;
    private Point? _swipeStart;
    private bool _isGameShown;
    private bool _isConnecting;
    private bool _isAway;
    private bool _isTyping;
    private bool _isInSettings;

    private RemoteComputer? Shown => _computers.All.FirstOrDefault(computer => computer.Fingerprint == _shownId) ?? _computers.All.FirstOrDefault();
    private bool IsOnGame => _isGameShown && _workspace is not null && !HasRoomForBoth;
    private bool HasRoomForBoth => Bounds.Width >= MinWidthForBoth && Bounds.Height >= MinHeightForBoth;

    public event Action? Drawn;

    public MobileView(RemoteComputers computers, string dataDirectory, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(computers);
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _computers = computers;
        _timeProvider = timeProvider;
        _layout = new PaneLayout(dataDirectory, isTouch: true, AllowSending);
        _consent = new AgentConsent(dataDirectory);
        _settings = new SettingsPage(_consent) { IsVisible = false };
        _home = new HomePage(timeProvider);
        _connection = new ConnectionBar(timeProvider);
        _sheet = new ComputersSheet { Margin = new Thickness(8, 16) };
        _shownPath = Path.Combine(dataDirectory, "computer");
        _shownId = File.Exists(_shownPath) ? File.ReadAllText(_shownPath) : string.Empty;
        _connectPage = new ConnectPage(computers) { IsVisible = false };
        _connectPage.UseThumbReach();
        _computerPage = new ComputerPage { IsVisible = false };
        _panes = [];
        InitializeComponent();
        TopLevel.SetAutoSafeAreaPadding(this, false);
        Pages.Children.AddRange([_home, _connectPage, _computerPage, _settings]);
        ComputersHost.Child = _sheet;
        ConnectionHost.Child = _connection;
        _connection.LostChanged += ShowConnection;
        _connection.SizeChanged += (_, _) => FitConnection();
        BackButton.Click += (_, _) => GoBack();
        _layout.BackRequested += () => GoBack();
        _layout.GameRequested += () => ShowGame(true);
        ConfirmButton.Click += (_, _) => EndConfirm(true);
        CancelButton.Click += (_, _) => EndConfirm(false);
        RenameButton.Click += (_, _) => EndRename(true);
        KeepNameButton.Click += (_, _) => EndRename(false);
        NameBox.KeyDown += OnNameKeyDown;
        RenamePanel.PointerPressed += OnRenamePanelPressed;
        ConfirmPrivacyButton.Click += (_, _) => OpenPage(ProjectPages.Privacy);
        _settings.PageRequested += OpenPage;
        Welcome.SettingsChosen += ShowSettings;
        _home.SettingsChosen += ShowSettings;
        _home.Chosen += Open;
        Welcome.ConnectChosen += () => ShowConnect(string.Empty);
        Welcome.ExampleChosen += OpenExample;
        _home.ComputersRequested += () => ShowComputers(true);
        ComputersPanel.PointerPressed += OnComputersPanelPressed;
        _sheet.Chosen += ShowComputer;
        _sheet.ConnectChosen += () => ShowConnect(string.Empty);
        _sheet.RemoveChosen += computer => Confirm(computer.Name, "Its tabs keep running there. To use it from here again you need a new link.", "Remove this computer", () => Remove(computer));
        _connectPage.Closed += GoHome;
        _connectPage.Connected += ShowComputer;
        _computerPage.RemoveRequested += Remove;
        computers.Changed += () => Dispatcher.UIThread.Post(Refresh);
        SizeChanged += OnSizeChanged;
        Pages.AddHandler(PointerPressedEvent, OnPagePressed, RoutingStrategies.Tunnel);
        Pages.AddHandler(PointerReleasedEvent, OnPageReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        Refresh();
    }

    public void OpenLink(string link)
    {
        ArgumentNullException.ThrowIfNull(link);

        ShowConnect(link);
    }

    public void Leave()
    {
        _isAway = true;
        _leftAt = _timeProvider.GetUtcNow();
        Refresh();
    }

    public void Return()
    {
        if (_isAway)
        {
            var isLong = _timeProvider.GetUtcNow() - _leftAt >= s_longAway;

            foreach (var computer in _computers.All)
            {
                if (isLong)
                {
                    computer.Reconnect();
                }
                else
                {
                    computer.TryAgain();
                }
            }
        }

        _isAway = false;
        Refresh();
    }

    public bool GoBack()
    {
        if (ConfirmPanel.IsVisible)
        {
            EndConfirm(false);
            return true;
        }

        if (RenamePanel.IsVisible)
        {
            EndRename(false);
            return true;
        }

        if (ComputersPanel.IsVisible)
        {
            ShowComputers(false);
            return true;
        }

        if (_home.IsVisible || Welcome.IsVisible)
        {
            return false;
        }

        if (IsOnGame)
        {
            ShowGame(false);
            return true;
        }

        GoHome();
        return true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);

        if (_top is null)
        {
            return;
        }

        _top.BackRequested += OnBackRequested;
        _top.RequestAnimationFrame(OnFirstFrame);

        if (_top.InsetsManager is { } insets)
        {
            insets.DisplayEdgeToEdgePreference = true;
            insets.SafeAreaChanged += OnSafeAreaChanged;
        }

        if (_top.InputPane is { } keyboard)
        {
            keyboard.StateChanged += OnKeyboardChanged;
        }

        FitToScreen();

        if (_isAway)
        {
            Return();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        if (_top is null)
        {
            return;
        }

        _top.BackRequested -= OnBackRequested;

        if (_top.InsetsManager is { } insets)
        {
            insets.SafeAreaChanged -= OnSafeAreaChanged;
        }

        if (_top.InputPane is { } keyboard)
        {
            keyboard.StateChanged -= OnKeyboardChanged;
        }

        _top = null;
    }

    private async void OnFirstFrame(TimeSpan time)
    {
        for (var i = 0; i < FirstFrames && ElementComposition.GetElementVisual(this) is { } visual; i++)
        {
            await visual.Compositor.RequestCompositionBatchCommitAsync().Rendered;
        }

        Drawn?.Invoke();
    }

    private void Open(RemoteComputer computer, IWorkspace? workspace)
    {
        _computer = computer;
        _workspace = workspace;
        _isGameShown = false;
        _panes[computer].Select(workspace);
        Refresh();
    }

    private void OpenExample()
    {
        GoHome();
        _examples = new ExampleWorkspaces(_timeProvider);
        var pane = new WorkspacesPane(_examples, string.Empty, _layout);
        pane.ConfirmRequested += Confirm;
        pane.RenameRequested += StartRename;
        pane.SelectionChanged += OnExampleSelected;
        pane.StateChanged += ShowBar;
        _examplePane = pane;
        Pages.Children.Add(pane);
        _workspace = _examples.All[0];
        pane.Select(_workspace);
        Refresh();
    }

    private void CloseExample()
    {
        if (_examplePane is not { } pane)
        {
            return;
        }

        _examplePane = null;
        pane.Show(false);
        Pages.Children.Remove(pane);
        _examples!.Dispose();
        _examples = null;
    }

    private void OnExampleSelected()
    {
        if (_examplePane is { Selected: null })
        {
            GoHome();
        }
    }

    private void GoHome()
    {
        CloseExample();
        _isInSettings = false;
        _connectPage.Stop();
        _isConnecting = false;
        _computer = null;
        _workspace = null;
        ComputersPanel.IsVisible = false;
        Refresh();
    }

    private void ShowComputer(RemoteComputer computer)
    {
        _shownId = computer.Fingerprint;
        File.WriteAllText(_shownPath, _shownId);
        GoHome();
    }

    private void ShowComputers(bool isShown)
    {
        ComputersPanel.IsVisible = isShown;
        ShowHome();
    }

    private void ShowHome()
    {
        if (_home.IsVisible)
        {
            _home.Show(_computers.All, Shown);
        }

        if (ComputersPanel.IsVisible)
        {
            _sheet.Show(_computers.All, Shown);
        }
    }

    private void ShowSettings()
    {
        _isInSettings = true;
        _settings.Show();
        Refresh();
    }

    private void ShowConnect(string link)
    {
        GoHome();
        _isConnecting = true;
        Refresh();
        _connectPage.Open(link);
    }

    private void ShowGame(bool isShown)
    {
        _isGameShown = isShown;
        Refresh();
    }

    private void Refresh()
    {
        UpdatePanes();
        var isReady = _computer is { Workspaces.IsKnown: true, Status: not RemoteComputerStatus.Removed };
        _connectPage.IsVisible = _isConnecting;
        _computerPage.IsVisible = _computer is not null && !isReady;
        var isHome = _computer is null && _examplePane is null && !_isConnecting && !_isInSettings;
        _settings.IsVisible = _isInSettings;
        Welcome.IsVisible = isHome && Shown is null;
        _home.IsVisible = isHome && Shown is not null;
        _layout.SetMode(HasRoomForBoth ? PaneMode.Both : IsOnGame ? PaneMode.Game : PaneMode.Chat);

        foreach (var (computer, pane) in _panes)
        {
            pane.Show(isReady && computer == _computer && !_isAway);
        }

        _examplePane?.Show(!_isAway);
        _connection.Show(isReady ? _computer : null);
        ShowConnection();

        if (_computerPage.IsVisible)
        {
            _computerPage.Show(_computer!);
        }

        ShowHome();
        ShowBar();
    }

    private void ShowConnection()
    {
        foreach (var (computer, pane) in _panes)
        {
            pane.SetConnected(computer != _computer || !_connection.IsLost);
        }

        FitConnection();
    }

    private void FitConnection()
    {
        var isOnChat = _layout.Mode == PaneMode.Chat;
        ConnectionHost.HorizontalAlignment = _layout.Mode == PaneMode.Both ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        ConnectionHost.Margin = new Thickness(12, Bar.IsVisible || !isOnChat ? 4 : HeaderHeight, 12, 0);
        _layout.SetChatInset(isOnChat && _connection.IsLost ? _connection.Bounds.Height : 0);
    }

    private void ShowBar()
    {
        var isOnGame = IsOnGame;
        Bar.IsVisible = _isInSettings || isOnGame || (_computer is not null && (_workspace is null || _computerPage.IsVisible));
        FitConnection();

        if (!Bar.IsVisible)
        {
            return;
        }

        var needsAnswer = isOnGame && _workspace!.State.Permission is not null;
        BarTitle.Text = _isInSettings ? "Settings" : isOnGame ? _workspace!.State.Title : _computer!.Name;
        BarDetails.Text = needsAnswer ? "The agent needs an answer" : isOnGame ? _workspace!.Info.Name : string.Empty;
        BarDetails.IsVisible = BarDetails.Text.Length > 0 && BarDetails.Text != BarTitle.Text;
        BarDetails.Classes.Set("attention", needsAnswer);
        BarDetails.Classes.Set("secondary", !needsAnswer);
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
            pane.RenameRequested += StartRename;
            pane.SelectionChanged += () => OnSelectionChanged(computer, pane);
            pane.StateChanged += OnTabChanged;
            pane.CloseStarted += GoHome;
            computer.Workspaces.Changed += Refresh;
            _panes.Add(computer, pane);
            Pages.Children.Add(pane);
        }

        foreach (var (computer, pane) in _panes)
        {
            if (!_computers.All.Contains(computer))
            {
                computer.Workspaces.Changed -= Refresh;
                _panes.Remove(computer);
                Pages.Children.Remove(pane);
            }
        }
    }

    private void OnSelectionChanged(RemoteComputer computer, WorkspacesPane pane)
    {
        if (computer != _computer || pane.Selected == _workspace)
        {
            return;
        }

        if (_workspace is not null && !computer.Workspaces.All.Contains(_workspace))
        {
            GoHome();
            return;
        }

        _workspace = pane.Selected;
        _isGameShown = false;
        Refresh();
    }

    private void OnTabChanged()
    {
        ShowHome();
        ShowBar();
    }

    private async void Remove(RemoteComputer computer)
    {
        GoHome();
        await _computers.RemoveAsync(computer);
    }

    private void Confirm(string text, string details, string label, Action confirmed)
    {
        _confirmed = confirmed;
        ConfirmText.Text = text;
        ConfirmDetails.Text = details;
        ConfirmButton.Content = label;
        ConfirmPrivacyButton.IsVisible = false;
        ConfirmPanel.IsVisible = true;
        _top?.FocusManager?.Focus(null);
    }

    private void StartRename(IWorkspace workspace)
    {
        _renamed = workspace;
        NameBox.Text = workspace.State.Title;
        RenamePanel.IsVisible = true;
        NameBox.Focus();
        NameBox.SelectAll();
    }

    private void EndRename(bool isKept)
    {
        var workspace = _renamed;
        _renamed = null;
        RenamePanel.IsVisible = false;
        _top?.FocusManager?.Focus(null);
        var name = NameBox.Text?.Trim() ?? string.Empty;

        if (isKept && workspace is not null && name != workspace.State.Title)
        {
            workspace.Rename(name);
        }
    }

    private bool AllowSending(IWorkspace workspace, Action allowed)
    {
        var agent = workspace.State.AgentName;

        if (_examplePane is not null || _consent.IsGiven(agent))
        {
            return true;
        }

        var maker = AgentMaker.Find(agent) ?? "the company that makes it";
        Confirm($"Send your messages to {agent}?", $"{agent} runs on your computer. It sends what you write, the files you add and what it reads in your game to {maker}, under your account there. Grove Games gets none of it.", $"Allow {agent}", () =>
        {
            _consent.Give(agent);
            allowed();
        });
        ConfirmPrivacyButton.IsVisible = true;
        return false;
    }

    private async void OpenPage(Uri page)
    {
        if (_top is { } top)
        {
            await top.Launcher.LaunchUriAsync(page);
        }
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

    private void FitToScreen()
    {
        var safe = _top?.InsetsManager?.SafeAreaPadding ?? default;
        var keyboard = _top?.InputPane is { State: InputPaneState.Open } pane ? pane.OccludedRect.Height : 0;

        var bottom = keyboard > 0 && !OperatingSystem.IsAndroid() ? Math.Max(safe.Bottom, keyboard) : safe.Bottom + keyboard;
        ComputersHost.Padding = ConfirmSheet.Padding = RenameSheet.Padding = new Thickness(0, 0, 0, bottom);

        if (keyboard == 0 && OperatingSystem.IsIOS())
        {
            bottom = Math.Max(0, bottom - HomeIndicatorOverlap);
        }

        _isTyping = keyboard > 0;
        Screen.Margin = new Thickness(safe.Left, safe.Top, safe.Right, bottom);
        Welcome.SetSafeArea(safe);
        ShowBar();
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        FitToScreen();
        Refresh();
    }

    private void OnPageReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_swipeStart is not { } start)
        {
            return;
        }

        _swipeStart = null;
        var moved = e.GetPosition(this) - start;

        if (moved.X >= SwipeLength && Math.Abs(moved.Y) < moved.X / 2)
        {
            GoBack();
        }
    }

    private void OnPagePressed(object? sender, PointerPressedEventArgs e)
    {
        var position = e.GetPosition(this);
        _swipeStart = position.X <= EdgeWidth && !IsOnGame ? position : null;

        if (_isTyping && e.Source is Visual pressed && pressed.FindAncestorOfType<TextBox>(includeSelf: true) is null && pressed.FindAncestorOfType<Button>(includeSelf: true) is null)
        {
            _top?.FocusManager?.Focus(null);
        }
    }

    private void OnComputersPanelPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == ComputersPanel)
        {
            ShowComputers(false);
        }
    }

    private void OnRenamePanelPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == RenamePanel)
        {
            EndRename(false);
        }
    }

    private void OnNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            e.Handled = true;
            EndRename(e.Key == Key.Enter);
        }
    }

    private void OnSafeAreaChanged(object? sender, SafeAreaChangedArgs e)
    {
        FitToScreen();
    }

    private void OnKeyboardChanged(object? sender, InputPaneStateEventArgs e)
    {
        FitToScreen();
    }

    private void OnBackRequested(object? sender, RoutedEventArgs e)
    {
        e.Handled = GoBack();
    }
}
