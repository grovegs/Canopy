using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.App.Computers;

public sealed partial class ConnectPage : UserControl
{
    private const string Title = "Connect to another computer";
    private const string Help = "In Canopy on the other computer, open the menu in front of the tabs, choose “Use … from another device” and copy the link. Then paste it here.";
    private const string PhoneTitle = "Connect to your computer";
    private const string ScannedHelp = "The link of your computer is here. Tap Connect to go on.";
    private const string ReachingHelp = "Looking for the other computer.";
    private const string AskingTitle = "Now allow it there";

    private readonly RemoteComputers _computers;
    private string _reachingHelp;
    private bool _isPhone;
    private bool _isScanned;
    private CancellationTokenSource? _attempt;

    public event Action<RemoteComputer>? Connected;
    public event Action? Closed;

    public ConnectPage(RemoteComputers computers)
    {
        ArgumentNullException.ThrowIfNull(computers);

        _computers = computers;
        _reachingHelp = ReachingHelp;
        InitializeComponent();
        ShowWaiting(false);
        LinkBox.KeyDown += OnLinkKeyDown;
        ConnectButton.Click += async (_, _) => await ConnectAsync();
        DownloadButton.Click += OnDownloadClick;
        CancelButton.Click += (_, _) => Close();
        CloseButton.Click += (_, _) => Close();
    }

    public void Open(string link = "")
    {
        LinkBox.Text = link;
        _isScanned = link.Length > 0;
        ShowStatus(string.Empty);
        ShowWaiting(_attempt is not null);

        if (link.Length == 0 && !_isPhone)
        {
            LinkBox.Focus();
        }
    }

    internal void Close()
    {
        Stop();
        Closed?.Invoke();
    }

    internal void UseSheet()
    {
        _isPhone = true;
        _reachingHelp = $"{ReachingHelp} If this device asks whether Canopy may find devices on your network, allow it.";
        Body.Margin = new Thickness(20, 12, 20, 20);
        Header.Margin = new Thickness(-8, 0);
        TitleText.HorizontalAlignment = HorizontalAlignment.Center;
        TitleText.VerticalAlignment = VerticalAlignment.Center;
        CloseButton.IsVisible = true;
        CancelButton.IsVisible = false;
        Buttons.HorizontalAlignment = HorizontalAlignment.Stretch;
        Buttons.Orientation = Orientation.Vertical;
        ConnectButton.Classes.Add("wide");
        ShowWaiting(false);
    }

    public void Stop()
    {
        _attempt?.Cancel();
    }

    private async Task ConnectAsync()
    {
        if (_attempt is not null)
        {
            return;
        }

        if (!PairingLink.TryParse(LinkBox.Text, out var link))
        {
            ShowStatus("This is not a Canopy link. It starts with canopy://pair");
            return;
        }

        using var attempt = new CancellationTokenSource();
        _attempt = attempt;
        ShowStatus(string.Empty);
        ShowWaiting(true);

        try
        {
            var status = await _computers.PairAsync(link, () => Dispatcher.Post(() => ShowAsking(attempt)), attempt.Token);

            if (status == RemoteConnectStatus.Connected && _computers.Find(link.Fingerprint) is { } computer)
            {
                Connected?.Invoke(computer);
            }
            else
            {
                ShowStatus(Describe(status));
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _attempt = null;
            ShowWaiting(false);
        }
    }

    private static string Describe(RemoteConnectStatus status)
    {
        return status switch
        {
            RemoteConnectStatus.ThisComputer => "This link is from this computer. Open it on the other one.",
            RemoteConnectStatus.NotPaired => "This link was used before or is older than 5 minutes. Copy a new one.",
            RemoteConnectStatus.Refused => "The other computer did not allow it. Copy a new link to try again.",
            RemoteConnectStatus.WrongComputer => "Another computer answered at this address. Copy a new link.",
            _ => "The other computer did not answer. Check that both are on the same network, and that its firewall lets Canopy accept connections.",
        };
    }

    private void ShowWaiting(bool isWaiting)
    {
        TitleText.Text = isWaiting ? "Connecting…" : _isPhone && _computers.All.IsEmpty ? PhoneTitle : Title;
        HelpText.Text = isWaiting ? _reachingHelp : _isPhone ? ScannedHelp : Help;
        Steps.IsVisible = _isPhone && !_isScanned && !isWaiting;
        HelpText.IsVisible = !Steps.IsVisible;
        Progress.IsVisible = isWaiting;
        LinkBox.IsVisible = !isWaiting;
        ConnectButton.IsVisible = !isWaiting;
        Buttons.IsVisible = !isWaiting || !_isPhone;
    }

    private void ShowAsking(CancellationTokenSource attempt)
    {
        if (_attempt == attempt)
        {
            TitleText.Text = AskingTitle;
            HelpText.Text = "Canopy on the other computer asks whether to let this device in. Click “Allow” there. Nothing more is needed here.";
        }
    }

    private void ShowStatus(string text)
    {
        StatusText.Text = text;
        StatusText.IsVisible = text.Length > 0;
    }

    private async void OnDownloadClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            await top.Launcher.LaunchUriAsync(ProjectPages.Repository);
        }
    }

    private async void OnLinkKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await ConnectAsync();
        }
    }
}
