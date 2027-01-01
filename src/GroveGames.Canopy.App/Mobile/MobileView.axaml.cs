using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GroveGames.Canopy.App.Computers;
using GroveGames.Canopy.App.Examples;
using GroveGames.Canopy.App.Games;
using GroveGames.Canopy.App.Motions;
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
    private readonly PageSlide _slide;
    private readonly Overlay _computersOverlay;
    private readonly Overlay _connectOverlay;
    private readonly Overlay _renameOverlay;
    private readonly Overlay _confirmOverlay;
    private MobilePage? _page;
    private string _shownId;
    private RemoteComputer? _computer;
    private IWorkspace? _workspace;
    private IWorkspace? _renamed;
    private ExampleWorkspaces? _examples;
    private WorkspacesPane? _examplePane;
    private Action? _removeExample;
    private Action? _confirmed;
    private TopLevel? _top;
    private DateTimeOffset _leftAt;
    private bool _isGameShown;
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
        _sheet = new ComputersSheet { Margin = new Thickness(8, 8, 8, 12) };
        _shownPath = Path.Combine(dataDirectory, "computer");
        _shownId = File.Exists(_shownPath) ? File.ReadAllText(_shownPath) : string.Empty;
        _connectPage = new ConnectPage(computers);
        _connectPage.UseSheet();
        _computerPage = new ComputerPage { IsVisible = false };
        _panes = [];
        _slide = new PageSlide();
        InitializeComponent();
        _computersOverlay = new Overlay(ComputersPanel, ComputersHost, OverlayKind.Sheet);
        _connectOverlay = new Overlay(ConnectPanel, ConnectSheet, OverlayKind.Sheet);
        _renameOverlay = new Overlay(RenamePanel, RenameCard, OverlayKind.Dialog);
        _confirmOverlay = new Overlay(ConfirmPanel, ConfirmCard, OverlayKind.Dialog);
        TopLevel.SetAutoSafeAreaPadding(this, false);
        Pages.Children.AddRange([_home, _computerPage, _settings]);
        ComputersList.Child = _sheet;
        ComputersHost.Margin = ConnectSheet.Margin = new Thickness(0, 0, 0, -Overlay.SheetReserve);
        ConnectSheet.Child = _connectPage;
        CloseComputersButton.Click += (_, _) => ShowComputers(false);
        ConnectionHost.Child = _connection;
        _connection.LostChanged += ShowConnection;
        BackButton.Click += (_, _) => GoBack();
        _layout.BackRequested += () => GoBack();
        _layout.GameRequested += () => ShowGame(true);
        ConfirmButton.Click += (_, _) => EndConfirm(true);
        CancelButton.Click += (_, _) => EndConfirm(false);
        RenameButton.Click += (_, _) => EndRename(true);
        KeepNameButton.Click += (_, _) => EndRename(false);
        NameBox.KeyDown += OnNameKeyDown;
        NameBox.PropertyChanged += OnNameChanged;
        RenamePanel.PointerPressed += OnRenamePanelPressed;
        ConfirmPanel.PointerPressed += OnConfirmPanelPressed;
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
        _sheet.RemoveChosen += computer => Confirm($"Remove {computer.Name}?", "Its tabs keep running there. To use it from here again you need a new link.", "Remove", () => Remove(computer), isLoss: true);
        _connectPage.Closed += CloseConnect;
        ConnectPanel.PointerPressed += OnConnectPanelPressed;
        _connectPage.Connected += ShowComputer;
        _computerPage.RemoveRequested += Remove;
        computers.Changed += () => Dispatcher.Post(Refresh);
        SizeChanged += OnSizeChanged;
        Pages.AddHandler(PointerPressedEvent, OnPagePressed, RoutingStrategies.Tunnel);
        var swipe = new SwipeRecognizer(isHorizontal: true, CanSwipe, StartSwipe);
        swipe.Moved += _slide.MoveTo;
        swipe.Released += EndSwipe;
        swipe.Cancelled += () => EndSwipe(double.NegativeInfinity);
        GestureRecognizers.Add(swipe);
        _computersOverlay.CloseBySwipe(() => ShowComputers(false));
        _connectOverlay.CloseBySwipe(_connectPage.Close);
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
        _slide.Cancel();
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
        if (_confirmOverlay.IsOpen)
        {
            EndConfirm(false);
            return true;
        }

        if (_renameOverlay.IsOpen)
        {
            EndRename(false);
            return true;
        }

        if (_connectOverlay.IsOpen)
        {
            _connectPage.Close();
            return true;
        }

        if (_computersOverlay.IsOpen)
        {
            ShowComputers(false);
            return true;
        }

        if (Dialogs.Children.OfType<StartDialog>().Any(static dialog => dialog.Close()))
        {
            return true;
        }

        if (_page is { Depth: 0 })
        {
            return false;
        }

        if (IsOnGame)
        {
            ShowGame(false);
            return true;
        }

        if (Pages.Children.OfType<WorkspacesPane>().Any(static pane => pane.CloseHistory()))
        {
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
        pane.SelectedClosed += GoHome;
        _examplePane = pane;
        Pages.Children.Add(pane);
        Dialogs.Children.Add(pane.Dialog);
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

        var examples = _examples!;
        _examplePane = null;
        _examples = null;
        _removeExample = () =>
        {
            pane.Show(false);
            Pages.Children.Remove(pane);
            Dialogs.Children.Remove(pane.Dialog);
            examples.Dispose();
        };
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
        CloseConnect();
        _computer = null;
        _workspace = null;
        _computersOverlay.Close();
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
        _computersOverlay.Show(isShown);
        ShowHome();
    }

    private void ShowHome()
    {
        if (_home.IsVisible)
        {
            _home.Show(_computers.All, Shown);
        }

        if (_computersOverlay.IsOpen)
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
        _connectOverlay.Open();
        _connectPage.Open(link);
    }

    private void CloseConnect()
    {
        if (_connectOverlay.IsOpen)
        {
            _connectOverlay.Close();
            _top?.FocusManager?.Focus(null);
        }
    }

    private void ShowGame(bool isShown)
    {
        _isGameShown = isShown;
        Refresh();
    }

    private void Refresh()
    {
        UpdatePanes();
        var page = FindPage();
        Turn(page);
        ShowPages(page);
        _connection.Show(_computer is not null && page.View is WorkspacesPane ? _computer : null);
        ShowConnection();

        if (page.View == _computerPage)
        {
            _computerPage.Show(_computer!);
        }

        ShowHome();
        ShowBar();
    }

    private MobilePage FindPage()
    {
        if (_isInSettings)
        {
            return new MobilePage(_settings, 1, hasBar: true);
        }

        if (_computer is not null && _computer is not { Workspaces.IsKnown: true, Status: not RemoteComputerStatus.Removed })
        {
            return new MobilePage(_computerPage, 1, hasBar: true);
        }

        if ((_computer is null ? _examplePane : _panes.GetValueOrDefault(_computer)) is { } pane)
        {
            return IsOnGame ? new MobilePage(pane, 2, hasBar: true) : new MobilePage(pane, 1, hasBar: _computer is not null && _workspace is null);
        }

        return new MobilePage(Shown is null ? Welcome : _home, 0, hasBar: false);
    }

    private void Turn(MobilePage page)
    {
        if (_page is not { } last)
        {
            _page = page;
            return;
        }

        _page = page;

        if (last.View == page.View && last.Depth == page.Depth)
        {
            return;
        }

        _slide.Cancel();

        if (last.Depth == page.Depth)
        {
            return;
        }

        var isSameView = last.View == page.View;
        Control[] leaving = [.. isSameView ? Array.Empty<Control>() : [last.View], .. last.HasBar ? [Bar] : Array.Empty<Control>()];
        Control[] arriving = [.. isSameView ? Array.Empty<Control>() : [page.View], .. page.HasBar ? [Bar] : Array.Empty<Control>()];
        page.View.IsVisible = true;
        Bar.IsVisible = last.HasBar || page.HasBar;

        if (_slide.Start(this, leaving, arriving, page.Depth > last.Depth, Refresh) && last.View is WorkspacesPane pane && !isSameView)
        {
            pane.Hold();
        }
    }

    private void ShowPages(MobilePage page)
    {
        Show(_computerPage, page);
        Show(_settings, page);
        Show(Welcome, page);
        Show(_home, page);

        if (page.View != Welcome)
        {
            page.View.Margin = new Thickness(0, page.HasBar && page.Depth == 1 ? PaneLayout.BarHeight : 0, 0, 0);
        }

        var isPaneLeaving = Pages.Children.OfType<WorkspacesPane>().Any(_slide.IsLeaving);

        if (!isPaneLeaving)
        {
            _layout.SetMode(HasRoomForBoth ? PaneMode.Both : IsOnGame ? PaneMode.Game : PaneMode.Chat);
        }

        foreach (var pane in _panes.Values)
        {
            pane.Show((pane == page.View && !_isAway) || _slide.IsLeaving(pane));
        }

        _examplePane?.Show(!_isAway);

        if (_removeExample is { } remove && !isPaneLeaving)
        {
            _removeExample = null;
            remove();
        }
    }

    private void Show(Control view, MobilePage page)
    {
        view.IsVisible = view == page.View || _slide.IsLeaving(view) || _slide.IsBelow(view);
    }

    private void ShowConnection()
    {
        foreach (var (computer, pane) in _panes)
        {
            pane.SetLost(computer == _computer && _connection.IsLost ? computer : null);
        }

        ConnectionHost.IsVisible = _workspace is null;
    }

    private void ShowBar()
    {
        if (_page is not { } page || _slide.IsLeaving(Bar))
        {
            return;
        }

        var isOnGame = IsOnGame;
        Bar.IsVisible = page.HasBar;

        if (!page.HasBar)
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
            pane.SelectedClosed += () => OnSelectedClosed(computer);
            pane.StateChanged += OnTabChanged;
            pane.CloseStarted += GoHome;
            computer.Workspaces.Changed += Refresh;
            _panes.Add(computer, pane);
            Pages.Children.Add(pane);
            Dialogs.Children.Add(pane.Dialog);
        }

        foreach (var (computer, pane) in _panes)
        {
            if (!_computers.All.Contains(computer))
            {
                computer.Workspaces.Changed -= Refresh;
                _panes.Remove(computer);
                Pages.Children.Remove(pane);
                Dialogs.Children.Remove(pane.Dialog);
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

    private void OnSelectedClosed(RemoteComputer computer)
    {
        if (computer == _computer)
        {
            GoHome();
        }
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

    private void Confirm(string text, string details, string label, Action confirmed, bool isLoss = false)
    {
        _confirmed = confirmed;
        ConfirmText.Text = text;
        ConfirmDetails.Text = details;
        ConfirmButton.Content = label;
        ConfirmButton.Classes.Set("accent", !isLoss);
        ConfirmButton.Classes.Set("danger", isLoss);
        ConfirmPrivacyButton.IsVisible = false;
        _confirmOverlay.Open();
        _top?.FocusManager?.Focus(null);
    }

    private void StartRename(IWorkspace workspace)
    {
        _renamed = workspace;
        NameBox.Text = workspace.State.Title;
        ShowCanRename();
        _renameOverlay.Open();
        NameBox.Focus();
        NameBox.SelectAll();
    }

    private void ShowCanRename()
    {
        RenameButton.IsEnabled = _renamed is not null && (NameBox.Text?.Trim() ?? string.Empty) != _renamed.State.Title;
    }

    private void EndRename(bool isKept)
    {
        var workspace = _renamed;
        _renamed = null;
        _renameOverlay.Close();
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
        Confirm($"Send your messages to {agent}?", $"{agent} runs on your computer. It sends what you write, the files you add and what it reads in your game to {maker}, under your account there. Grove Games gets none of it.", "Allow", () =>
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
        _confirmOverlay.Close();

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
        ConfirmPanel.Padding = RenamePanel.Padding = Dialogs.Margin = new Thickness(0, 0, 0, keyboard > 0 ? bottom : 0);

        if (keyboard == 0 && OperatingSystem.IsIOS())
        {
            bottom = Math.Max(0, bottom - HomeIndicatorOverlap);
        }

        ComputersHost.Padding = ConnectSheet.Padding = new Thickness(0, 0, 0, bottom + Overlay.SheetReserve);
        ComputersPanel.Padding = ConnectPanel.Padding = new Thickness(0, safe.Top, 0, 0);
        _isTyping = keyboard > 0;
        Screen.Margin = new Thickness(safe.Left, safe.Top, safe.Right, bottom);
        Welcome.SetSafeArea(new Thickness(safe.Left, safe.Top, safe.Right, keyboard > 0 ? safe.Bottom : bottom));
        ShowBar();
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        FitToScreen();
        Refresh();
    }

    private bool CanSwipe(object? source)
    {
        return _page is { Depth: 1 }
            && !_slide.IsMoving
            && source is Visual pressed
            && (pressed == this || Screen.IsVisualAncestorOf(pressed))
            && pressed.FindAncestorOfType<TextBox>(includeSelf: true) is null
            && pressed.FindAncestorOfType<IGameView>(includeSelf: true) is null
            && !Pages.Children.OfType<WorkspacesPane>().Any(static pane => pane.IsHistoryOpen);
    }

    private bool StartSwipe()
    {
        if (_page is not { Depth: 1 } page || _slide.IsMoving)
        {
            return false;
        }

        Control below = Shown is null ? Welcome : _home;
        below.IsVisible = true;

        if (!_slide.Follow(this, page.HasBar ? [page.View, Bar] : [page.View], [below]))
        {
            below.IsVisible = false;
            return false;
        }

        _home.Margin = default;
        ShowHome();
        return true;
    }

    private void EndSwipe(double speed)
    {
        _slide.Release(this, speed, () => GoBack(), Refresh);
    }

    private void OnPagePressed(object? sender, PointerPressedEventArgs e)
    {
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

    private void OnRenamePanelPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == RenamePanel)
        {
            EndRename(false);
        }
    }

    private void OnNameChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextBox.TextProperty)
        {
            ShowCanRename();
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
