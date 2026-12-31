using Avalonia;
using Avalonia.Controls;

namespace GroveGames.Canopy.App.Motions;

internal sealed class PageSlide
{
    private static readonly TimeSpan s_duration = TimeSpan.FromMilliseconds(350);

    private Control[] _leaving;
    private CancellationTokenSource? _running;

    public PageSlide()
    {
        _leaving = [];
    }

    public bool IsLeaving(Control page)
    {
        return Array.IndexOf(_leaving, page) >= 0;
    }

    public bool Start(Control host, Control[] leaving, Control[] arriving, bool isForward, Action ended)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(leaving);
        ArgumentNullException.ThrowIfNull(arriving);
        ArgumentNullException.ThrowIfNull(ended);

        Cancel();

        if (Motion.Find(host) is not { } motion || !host.IsEffectivelyVisible || host.Bounds.Width <= 0)
        {
            return false;
        }

        var width = isForward ? host.Bounds.Width : -host.Bounds.Width;
        _leaving = leaving;
        _running = new CancellationTokenSource();

        foreach (var page in leaving)
        {
            page.IsHitTestVisible = false;
            motion.Move(page, default, new Vector3D(-width, 0, 0), s_duration);
        }

        foreach (var page in arriving)
        {
            motion.Move(page, new Vector3D(width, 0, 0), default, s_duration);
        }

        Run(motion, host, ended, _running.Token);
        return true;
    }

    public void Cancel()
    {
        if (_running is not { } running)
        {
            return;
        }

        _running = null;
        running.Cancel();
        var leaving = _leaving;
        _leaving = [];

        foreach (var page in leaving)
        {
            page.IsHitTestVisible = true;
            Motion.Find(page)?.Move(page, default, default, TimeSpan.FromMilliseconds(1));
        }
    }

    private async void Run(Motion motion, Control host, Action ended, CancellationToken cancellationToken)
    {
        try
        {
            await motion.WaitAsync(host, s_duration, cancellationToken);
            Cancel();
            ended();
        }
        catch (OperationCanceledException)
        {
        }
    }
}
