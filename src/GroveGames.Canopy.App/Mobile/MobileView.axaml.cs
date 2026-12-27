using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GroveGames.Canopy.App.Computers;
using GroveGames.Canopy.App.Workspaces;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Mobile;

// Canopy on a phone or a tablet: the computers and their tabs first, then one tab on the whole screen.
public sealed partial class MobileView : UserControl
{
    private const double MinWidthForBoth = 640;
    private const double MinHeightForBoth = 480;
    private static readonly TimeSpan s_longAway = TimeSpan.FromSeconds(10);

    private readonly RemoteComputers _computers;
    private readonly TimeProvider _timeProvider;
    private readonly PaneLayout _layout;
    private readonly HomePage _home;
    private readonly ConnectPage _connectPage;
    private readonly ComputerPage _computerPage;
    private readonly Dictionary<RemoteComputer, WorkspacesPane> _panes;
    private RemoteComputer? _computer;
    private IWorkspace? _workspace;
    private Action? _confirmed;
    private TopLevel? _top;
    private long _leftAt;
    private bool _isChatShown;
    private bool _isConnecting;
    private bool _isAway;
    private bool _isTyping;

    private bool HasRoomForBoth => Bounds.Width >= MinWidthForBoth && Bounds.Height >= MinHeightForBoth;

    public MobileView(RemoteComputers computers, string dataDirectory, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(computers);
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _computers = computers;
        _timeProvider = timeProvider;
        _layout = new PaneLayout(dataDirectory, isTouch: true);
        _home = new HomePage();
        _connectPage = new ConnectPage(computers) { IsVisible = false };
        _connectPage.UseThumbReach();
        _computerPage = new ComputerPage { IsVisible = false };
        _panes = [];
        _isChatShown = true;
        InitializeComponent();
        TopLevel.SetAutoSafeAreaPadding(this, false);
        Pages.Children.AddRange([_home, _connectPage, _computerPage]);
        TabsButton.Click += (_, _) => GoBack();
        GameButton.Click += (_, _) => ShowChat(false);
        ChatButton.Click += (_, _) => ShowChat(true);
        ConfirmButton.Click += (_, _) => EndConfirm(true);
        CancelButton.Click += (_, _) => EndConfirm(false);
        _home.Chosen += Open;
        _home.ConnectChosen += () => ShowConnect(string.Empty);
        _home.RemoveChosen += computer => Confirm(computer.Name, "Its tabs keep running there. To use it from here again you need a new link.", "Remove this computer", () => Remove(computer));
        _connectPage.Closed += GoHome;
        _connectPage.Connected += _ => GoHome();
        _computerPage.RemoveRequested += Remove;
        computers.Changed += () => Dispatcher.UIThread.Post(Refresh);
        SizeChanged += OnSizeChanged;
        Pages.AddHandler(PointerPressedEvent, OnPagePressed, RoutingStrategies.Tunnel);
        Refresh();
    }

    // The camera of the phone opens the link of a QR code.
    public void OpenLink(string link)
    {
        ArgumentNullException.ThrowIfNull(link);

        ShowConnect(link);
    }

    // The app is no longer on the screen, so nothing has to be sent to it.
    public void Leave()
    {
        _isAway = true;
        _leftAt = _timeProvider.GetTimestamp();
        Refresh();
    }

    // The system may have cut the connections without telling.
    public void Return()
    {
        if (_isAway && _timeProvider.GetElapsedTime(_leftAt) >= s_longAway)
        {
            foreach (var computer in _computers.All)
            {
                computer.Reconnect();
            }
        }

        _isAway = false;
        Refresh();
    }

    // Returns false when there is nothing to go back to.
    public bool GoBack()
    {
        if (ConfirmPanel.IsVisible)
        {
            EndConfirm(false);
            return true;
        }

        if (_home.IsVisible)
        {
            return false;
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

        // Android tells that its old window went away, but not that this new one came.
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

    private void Open(RemoteComputer computer, IWorkspace? workspace)
    {
        _computer = computer;
        _workspace = workspace;
        _panes[computer].Select(workspace);
        Refresh();
    }

    private void GoHome()
    {
        _connectPage.Stop();
        _isConnecting = false;
        _computer = null;
        _workspace = null;
        Refresh();
    }

    private void ShowConnect(string link)
    {
        GoHome();
        _isConnecting = true;
        Refresh();
        _connectPage.Open(link);
    }

    private void ShowChat(bool isShown)
    {
        _isChatShown = isShown;
        Refresh();
    }

    private void Refresh()
    {
        UpdatePanes();
        var isReady = _computer is { Workspaces.IsLoaded: true };
        _connectPage.IsVisible = _isConnecting;
        _computerPage.IsVisible = _computer is not null && !isReady;
        _home.IsVisible = _computer is null && !_isConnecting;
        _layout.SetMode(HasRoomForBoth ? PaneMode.Both : _isChatShown ? PaneMode.Chat : PaneMode.Game);

        foreach (var (computer, pane) in _panes)
        {
            pane.Show(isReady && computer == _computer && !_isAway);
        }

        if (_computerPage.IsVisible)
        {
            _computerPage.Show(_computer!);
        }

        if (_home.IsVisible)
        {
            _home.Show(_computers.All);
        }

        ShowBar();
    }

    // The keyboard needs the room of the bar. A dot shows that the side the user does not see asks something.
    private void ShowBar()
    {
        Bar.IsVisible = _computer is not null && !_isTyping;
        GameButton.IsVisible = ChatButton.IsVisible = _workspace is not null && !HasRoomForBoth;
        GameButton.Classes.Set("selected", !_isChatShown);
        ChatButton.Classes.Set("selected", _isChatShown);
        GameDot.IsVisible = _isChatShown && _workspace is { State.IsAsking: true };
        ChatDot.IsVisible = !_isChatShown && _workspace is { State.Permission: not null };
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
            pane.SelectionChanged += () => OnSelectionChanged(computer, pane);
            pane.StateChanged += OnTabChanged;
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

    // After a tab was closed the user picks the next one.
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
        ShowBar();
    }

    private void OnTabChanged()
    {
        if (_home.IsVisible)
        {
            _home.Show(_computers.All);
        }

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
        ConfirmPanel.IsVisible = true;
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

    // Keeps everything clear of the camera, the home indicator and the keyboard.
    private void FitToScreen()
    {
        var safe = _top?.InsetsManager?.SafeAreaPadding ?? default;
        var keyboard = _top?.InputPane is { State: InputPaneState.Open } pane ? pane.OccludedRect.Height : 0;

        // Android counts the keyboard from its navigation bar, iOS from the edge of the screen.
        var bottom = keyboard > 0 && !OperatingSystem.IsAndroid() ? Math.Max(safe.Bottom, keyboard) : safe.Bottom + keyboard;
        _isTyping = keyboard > 0;
        Screen.Margin = new Thickness(safe.Left, safe.Top, safe.Right, bottom);
        ConfirmSheet.Padding = new Thickness(0, 0, 0, safe.Bottom);
        ShowBar();
    }

    // Android tells its insets before it knows how dense the screen is, so they are read again.
    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        FitToScreen();
        Refresh();
    }

    // iOS has no key that closes the keyboard, so a tap on the conversation does.
    private void OnPagePressed(object? sender, PointerPressedEventArgs e)
    {
        if (_isTyping && e.Source is Visual pressed && pressed.FindAncestorOfType<TextBox>(includeSelf: true) is null && pressed.FindAncestorOfType<Button>(includeSelf: true) is null)
        {
            _top?.FocusManager?.Focus(null);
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
