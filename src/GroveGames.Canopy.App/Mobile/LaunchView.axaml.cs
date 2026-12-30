using Avalonia.Controls;
using Avalonia.Threading;

namespace GroveGames.Canopy.App.Mobile;

public sealed partial class LaunchView : UserControl
{
    private static readonly TimeSpan s_shortest = TimeSpan.FromMilliseconds(700);
    private static readonly TimeSpan s_longest = TimeSpan.FromMilliseconds(2500);
    private static readonly TimeSpan s_fade = TimeSpan.FromMilliseconds(250);

    private readonly TimeProvider _timeProvider;
    private ITimer? _timer;
    private bool _isSeen;
    private bool _isReady;
    private bool _isOver;

    public LaunchView(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _timeProvider = timeProvider;
        InitializeComponent();
    }

    public void Start()
    {
        if (_timer is null)
        {
            Schedule(s_shortest, OnSeen);
        }
    }

    public void SetReady(bool isReady)
    {
        _isReady = isReady;

        if (_isSeen && isReady)
        {
            End();
        }
    }

    public void End()
    {
        if (_isOver)
        {
            return;
        }

        _isOver = true;
        Opacity = 0;
        Schedule(s_fade, Remove);
    }

    private void OnSeen()
    {
        _isSeen = true;

        if (_isReady)
        {
            End();
            return;
        }

        Schedule(s_longest - s_shortest, End);
    }

    private void Remove()
    {
        _timer?.Dispose();
        (Parent as Panel)?.Children.Remove(this);
    }

    private void Schedule(TimeSpan delay, Action action)
    {
        _timer?.Dispose();
        _timer = _timeProvider.CreateTimer(static action => Dispatcher.UIThread.Post((Action)action!), action, delay, Timeout.InfiniteTimeSpan);
    }
}
