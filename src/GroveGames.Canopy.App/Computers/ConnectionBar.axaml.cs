using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.App.Computers;

public sealed partial class ConnectionBar : UserControl
{
    private static readonly TimeSpan s_grace = TimeSpan.FromSeconds(1);

    private readonly TimeProvider _timeProvider;
    private readonly bool _hasDetails;
    private RemoteComputer? _computer;
    private ITimer? _timer;

    public bool IsLost => IsVisible;

    public event Action? LostChanged;

    public ConnectionBar(TimeProvider timeProvider, bool hasDetails = false)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _timeProvider = timeProvider;
        _hasDetails = hasDetails;
        InitializeComponent();

        if (!hasDetails)
        {
            Frame.Classes.Add("floating");
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Top;
        }

        RetryButton.Click += (_, _) => _computer?.TryAgain();
    }

    public void Show(RemoteComputer? computer)
    {
        if (computer != _computer)
        {
            _computer = computer;
            End();
        }

        if (computer is null || computer.Workspaces.IsLoaded)
        {
            End();
            return;
        }

        if (IsVisible || computer.Status is RemoteComputerStatus.Offline or RemoteComputerStatus.Removed)
        {
            Describe(computer);
            return;
        }

        _timer ??= _timeProvider.CreateTimer(static bar => Dispatcher.UIThread.Post(((ConnectionBar)bar!).EndGrace), this, s_grace, Timeout.InfiniteTimeSpan);
    }

    private void Describe(RemoteComputer computer)
    {
        StopTimer();
        var isConnecting = computer.Status is RemoteComputerStatus.Connecting or RemoteComputerStatus.Connected;
        StatusText.Text = isConnecting ? $"{(computer.Workspaces.IsKnown ? "Reconnecting" : "Connecting")} to {computer.Name}…" : $"{computer.Name} {ComputerSummary.Describe(computer)}";
        Waiting.IsVisible = isConnecting;
        RetryButton.IsVisible = computer.Status == RemoteComputerStatus.Offline;
        DetailsText.Text = ComputerSummary.Explain(computer);
        DetailsText.IsVisible = _hasDetails && DetailsText.Text.Length > 0;
        ToolTip.SetTip(StatusText, _hasDetails || DetailsText.Text.Length == 0 ? null : DetailsText.Text);
        SetShown(true);
    }

    private void EndGrace()
    {
        if (_timer is not null && _computer is { Workspaces.IsLoaded: false } computer)
        {
            Describe(computer);
        }
    }

    private void End()
    {
        StopTimer();
        SetShown(false);
    }

    private void StopTimer()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private void SetShown(bool isShown)
    {
        if (IsVisible != isShown)
        {
            IsVisible = isShown;
            LostChanged?.Invoke();
        }
    }
}
