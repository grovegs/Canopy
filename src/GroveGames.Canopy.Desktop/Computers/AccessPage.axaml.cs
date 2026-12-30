using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.App;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Server;
using GroveGames.Canopy.Server.Tunnels;

namespace GroveGames.Canopy.Desktop.Computers;

public sealed partial class AccessPage : UserControl
{
    private readonly RemoteAccess _access;
    private readonly QrCodeView _code;
    private bool _isShowing;
    private bool _hasLink;
    private int _devicesBefore;

    private string LinkHint => "It works once, for 5 minutes. " + _access.Tunnel switch
    {
        TunnelStatus.Ready => "It also works from another network.",
        TunnelStatus.Starting => "Both devices must be on the same network. Canopy is getting other networks ready…",
        TunnelStatus.Failed => "Both devices must be on the same network. Other networks do not work at the moment, and Canopy keeps trying.",
        _ => "Both devices must be on the same network.",
    };

    public AccessPage(RemoteAccess access)
    {
        ArgumentNullException.ThrowIfNull(access);

        _access = access;
        InitializeComponent();
        TitleText.Text = $"Use {ThisComputer.LabelInText} from another device";
        BodyText.Text = "Open Canopy on a phone, a tablet or another computer and use your tabs from there. Whoever connects can do everything your agents can do here, so allow only devices that are yours. From other networks the connection goes through Cloudflare, which sees only encrypted data. Canopy downloads its cloudflared program for that, under Cloudflare's terms.";
        AccessSwitch.IsCheckedChanged += OnSwitched;
        CodeButton.Click += (_, _) => ShowCode();
        CopyButton.Click += OnCopyClick;
        _code = new QrCodeView();
        CodePanel.Child = _code;
    }

    public void Open()
    {
        HideCode();
        ProblemText.IsVisible = false;
        Refresh();
        ShowCode();
    }

    public void Refresh()
    {
        if (!AccessSwitch.IsEnabled)
        {
            return;
        }

        _isShowing = true;
        AccessSwitch.IsChecked = _access.IsOn;
        _isShowing = false;
        LinkPanel.IsVisible = _access.IsOn;

        if (CodePanel.IsVisible && _access.Devices.Length > _devicesBefore)
        {
            HideCode();
        }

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

    private void ShowCode()
    {
        if (!_access.IsOn)
        {
            return;
        }

        _code.Show(_access.CreateLink().ToString());
        _devicesBefore = _access.Devices.Length;
        _hasLink = true;
        CodePanel.IsVisible = true;
        CodeButton.Content = "New code";
        LinkText.Text = $"Point the camera of the phone at it. Canopy has to be installed there. {LinkHint}";
    }

    private void HideCode()
    {
        _hasLink = false;
        CodePanel.IsVisible = false;
        CodeButton.Content = "Show code for a phone";
    }

    private void AddDevice(RemotePeer device)
    {
        var name = new TextBlock { Text = device.Name, TextTrimming = TextTrimming.CharacterEllipsis };
        var seen = new TextBlock { Text = _access.IsConnected(device.Fingerprint) ? "Connected now" : $"Last connected {device.SeenAt.ToLocalTime().ToString("MMM d, HH:mm", CultureInfo.InvariantCulture)}" };
        seen.Classes.Add("secondary");
        var details = new StackPanel { Spacing = 4, Children = { name, seen } };

        if (!_access.KnowsTunnel(device))
        {
            var hint = new TextBlock { Text = $"Open Canopy there once on this network. Until then it cannot find {ThisComputer.LabelInText} from outside.", TextWrapping = TextWrapping.Wrap };
            hint.Classes.Add("attention");
            details.Children.Add(hint);
        }

        var remove = new Button { Content = "Remove", VerticalAlignment = VerticalAlignment.Center };
        remove.Click += async (_, _) =>
        {
            remove.IsEnabled = false;
            await _access.RemoveDeviceAsync(device.Fingerprint);
        };
        Grid.SetColumn(remove, 1);
        var row = new Border { Child = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { details, remove } } };
        row.Classes.Add("line");
        DeviceList.Children.Add(row);
    }

    private async void OnSwitched(object? sender, RoutedEventArgs e)
    {
        if (_isShowing)
        {
            return;
        }

        ProblemText.IsVisible = false;
        AccessSwitch.IsEnabled = false;
        SwitchWaiting.IsVisible = true;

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
        SwitchWaiting.IsVisible = false;
        HideCode();
        Refresh();
        ShowCode();
    }

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard || !_access.IsOn)
        {
            return;
        }

        HideCode();
        _hasLink = true;
        await clipboard.SetTextAsync(_access.CreateLink().ToString());
        LinkText.Text = $"Copied. On the other computer, choose “Connect to another computer” and paste it. {LinkHint}";
    }
}
