using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.App.Computers;

// Pairs with a computer by the link it gave.
public sealed partial class ConnectPage : UserControl
{
    private const string Title = "Connect to another computer";
    private const string Help = "In Canopy on the other computer, open the menu in front of the tabs, choose “Allow access” and copy a link. Then paste it here.";
    private const string ReachingHelp = "Looking for the other computer.";
    private const string AskingTitle = "Now allow it there";

    private readonly RemoteComputers _computers;
    private string _reachingHelp;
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
        CancelButton.Click += (_, _) => Close();
    }

    // A link that was opened is filled in, and connecting stays a decision of the user.
    public void Open(string link = "")
    {
        LinkBox.Text = link;
        ShowStatus(string.Empty);

        if (link.Length == 0)
        {
            LinkBox.Focus();
        }
    }

    // On a phone the thumb reaches the lower half, and the keyboard pushes this up.
    internal void UseThumbReach()
    {
        _reachingHelp = $"{ReachingHelp} If this device asks whether Canopy may find devices on your network, allow it.";
        Body.VerticalAlignment = VerticalAlignment.Bottom;
        Buttons.Orientation = Orientation.Vertical;
        ConnectButton.Classes.Add("wide");
        CancelButton.Classes.Add("wide");
    }

    // Leaving the page gives up, so the other computer does not let in someone who went away.
    public void Stop()
    {
        _attempt?.Cancel();
    }

    private void Close()
    {
        Stop();
        Closed?.Invoke();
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
            var status = await _computers.PairAsync(link, () => Dispatcher.UIThread.Post(() => ShowAsking(attempt)), attempt.Token);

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
            // The user left the page.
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

    // Takes the place of the link, so it is clear that a tap did something.
    private void ShowWaiting(bool isWaiting)
    {
        TitleText.Text = isWaiting ? "Connecting…" : Title;
        HelpText.Text = isWaiting ? _reachingHelp : Help;
        Progress.IsVisible = isWaiting;
        LinkBox.IsVisible = !isWaiting;
        ConnectButton.IsVisible = !isWaiting;
    }

    private void ShowAsking(CancellationTokenSource attempt)
    {
        if (_attempt == attempt)
        {
            TitleText.Text = AskingTitle;
            HelpText.Text = "Canopy on the other computer asks whether to let this device in. Click “Allow” there. This page goes on by itself.";
        }
    }

    private void ShowStatus(string text)
    {
        StatusText.Text = text;
        StatusText.IsVisible = text.Length > 0;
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
