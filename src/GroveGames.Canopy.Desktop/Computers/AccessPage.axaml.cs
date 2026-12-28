using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using GroveGames.Canopy.App;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Server;
using GroveGames.Canopy.Server.Tunnels;

namespace GroveGames.Canopy.Desktop.Computers;

// Lets other devices use this computer, and takes that back.
public sealed partial class AccessPage : UserControl
{
    private readonly RemoteAccess _access;
    private readonly QrCodeView _code;
    private bool _isShowing;
    private bool _hasLink;

    private string LinkHint => "It works once, for 5 minutes. " + _access.Tunnel switch
    {
        TunnelStatus.Ready => "It also works from another network.",
        TunnelStatus.Starting => "Both devices must be on the same network. Canopy is getting other networks ready…",
        TunnelStatus.Failed => "Both devices must be on the same network. Other networks do not work at the moment, and Canopy keeps trying.",
        _ => "Both devices must be on the same network.",
    };

    public event Action? Closed;

    public AccessPage(RemoteAccess access)
    {
        ArgumentNullException.ThrowIfNull(access);

        _access = access;
        InitializeComponent();
        TitleText.Text = $"Allow access to {ThisComputer.LabelInText}";
        BodyText.Text = "Use this Canopy from another computer, a phone or a tablet. Whoever connects can do everything your agents can do here, so allow only devices that are yours. From other networks the connection goes through Cloudflare, which sees only encrypted data. Canopy downloads its cloudflared program for that, under Cloudflare's terms.";
        AccessSwitch.IsCheckedChanged += OnSwitched;
        CodeButton.Click += OnCodeClick;
        CopyButton.Click += OnCopyClick;
        _code = new QrCodeView();
        CodePanel.Child = _code;
        DoneButton.Click += (_, _) => Closed?.Invoke();
    }

    public void Open()
    {
        _hasLink = false;
        CodePanel.IsVisible = false;
        ProblemText.IsVisible = false;
        Refresh();
    }

    public void Refresh()
    {
        _isShowing = true;
        AccessSwitch.IsChecked = _access.IsOn;
        _isShowing = false;
        LinkPanel.IsVisible = _access.IsOn;

        // What it says about a link it has given stays true for that link.
        if (!_hasLink)
        {
            LinkText.Text = LinkHint;
        }

        DeviceList.Children.Clear();

        foreach (var device in _access.Devices)
        {
            AddDevice(device);
        }

        DevicesPanel.IsVisible = DeviceList.Children.Count > 0;
    }

    private void AddDevice(RemotePeer device)
    {
        var name = new TextBlock { Text = device.Name, TextTrimming = TextTrimming.CharacterEllipsis };
        var seen = new TextBlock { Text = _access.IsConnected(device.Fingerprint) ? "Connected now" : $"Last connected {device.SeenAt.ToLocalTime().ToString("MMM d, HH:mm", CultureInfo.InvariantCulture)}", FontSize = 11 };
        seen.Classes.Add("secondary");
        var remove = new Button { Content = "Remove" };
        remove.Click += async (_, _) => await _access.RemoveDeviceAsync(device.Fingerprint);
        Grid.SetColumn(remove, 1);
        DeviceList.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { new StackPanel { Children = { name, seen } }, remove } });
    }

    private async void OnSwitched(object? sender, RoutedEventArgs e)
    {
        if (_isShowing)
        {
            return;
        }

        ProblemText.IsVisible = false;
        AccessSwitch.IsEnabled = false;

        try
        {
            if (AccessSwitch.IsChecked == true)
            {
                await _access.TurnOnAsync(CancellationToken.None);
            }
            else
            {
                await _access.TurnOffAsync();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ProblemText.Text = $"This did not work. Another program, or a second Canopy, may be using port {RemoteServer.DefaultEndPoint.Port}.\n\n{exception.Message}";
            ProblemText.IsVisible = true;
        }

        AccessSwitch.IsEnabled = true;
        CodePanel.IsVisible = false;
        _hasLink = false;
        Refresh();
    }

    private void OnCodeClick(object? sender, RoutedEventArgs e)
    {
        if (!_access.IsOn)
        {
            return;
        }

        _code.Show(_access.CreateLink().ToString());
        CodePanel.IsVisible = true;
        _hasLink = true;
        LinkText.Text = $"Point the camera of the phone at it. Canopy has to be installed there. {LinkHint}";
    }

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard || !_access.IsOn)
        {
            return;
        }

        // Only the newest link works.
        CodePanel.IsVisible = false;
        _hasLink = true;
        await clipboard.SetTextAsync(_access.CreateLink().ToString());
        LinkText.Text = $"Copied. On the other computer, choose “Connect to another computer” and paste it. {LinkHint}";
    }
}
