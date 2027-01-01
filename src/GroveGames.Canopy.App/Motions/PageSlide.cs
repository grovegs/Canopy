using Avalonia;
using Avalonia.Controls;

namespace GroveGames.Canopy.App.Motions;

internal sealed class PageSlide
{
    private static readonly TimeSpan s_duration = TimeSpan.FromMilliseconds(350);

    private Control[] _leaving;
    private Control[] _followed;
    private Control[] _below;
    private CancellationTokenSource? _running;
    private double _width;
    private double _offset;
    private double _thrownFrom;
    private double _speed;

    public bool IsMoving => _running is not null || _followed.Length > 0;

    public PageSlide()
    {
        _leaving = [];
        _followed = [];
        _below = [];
    }

    public bool IsLeaving(Control page)
    {
        return Array.IndexOf(_leaving, page) >= 0;
    }

    public bool IsBelow(Control page)
    {
        return Array.IndexOf(_below, page) >= 0;
    }

    public bool Follow(Control host, Control[] pages, Control[] below)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(below);

        Cancel();

        if (!host.IsEffectivelyVisible || host.Bounds.Width <= 0)
        {
            return false;
        }

        _width = host.Bounds.Width;
        _followed = pages;
        _below = below;
        MoveTo(0);
        return true;
    }

    public void MoveTo(double distance)
    {
        _offset = Math.Clamp(distance, 0, _width);

        foreach (var page in _followed)
        {
            Motion.Place(page, new Vector3D(_offset, 0, 0));
        }

        foreach (var page in _below)
        {
            Motion.Place(page, new Vector3D(_offset - _width, 0, 0));
        }
    }

    public void Release(Control host, double speed, Action leave, Action stayed)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(leave);
        ArgumentNullException.ThrowIfNull(stayed);

        if (_followed.Length == 0)
        {
            return;
        }

        if (!Elastic.IsThrownPastHalf(_offset, speed, _width))
        {
            Return(host, speed, stayed);
            return;
        }

        (_thrownFrom, _speed) = (_offset, speed);
        leave();
        (_thrownFrom, _speed) = (0, 0);

        if (_followed.Length > 0)
        {
            Return(host, 0, stayed);
        }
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
            Move(motion, page, _thrownFrom, -width);
        }

        foreach (var page in arriving)
        {
            Move(motion, page, width + _thrownFrom, 0);
        }

        Run(motion, host, s_duration, ended, _running.Token);
        return true;
    }

    public void Cancel()
    {
        var followed = (Control[])[.. _followed, .. _below];
        _followed = [];
        _below = [];

        foreach (var page in followed)
        {
            Motion.Place(page, default);
        }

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

    private void Return(Control host, double speed, Action stayed)
    {
        if (Motion.Find(host) is not { } motion)
        {
            Cancel();
            stayed();
            return;
        }

        var limited = new Vector3D(Motion.LimitSpeed(_offset, speed), 0, 0);

        foreach (var page in _followed)
        {
            motion.Spring(page, new Vector3D(_offset, 0, 0), default, limited, s_duration);
        }

        foreach (var page in _below)
        {
            motion.Spring(page, new Vector3D(_offset - _width, 0, 0), new Vector3D(-_width, 0, 0), limited, s_duration);
        }

        _running = new CancellationTokenSource();
        Run(motion, host, s_duration, stayed, _running.Token);
    }

    private void Move(Motion motion, Control page, double from, double to)
    {
        if (_thrownFrom == 0)
        {
            motion.Move(page, new Vector3D(from, 0, 0), new Vector3D(to, 0, 0), s_duration);
            return;
        }

        motion.Spring(page, new Vector3D(from, 0, 0), new Vector3D(to, 0, 0), new Vector3D(Motion.LimitSpeed(from - to, _speed), 0, 0), s_duration);
    }

    private async void Run(Motion motion, Control host, TimeSpan duration, Action ended, CancellationToken cancellationToken)
    {
        try
        {
            await motion.WaitAsync(host, duration, cancellationToken);
            Cancel();
            ended();
        }
        catch (OperationCanceledException)
        {
        }
    }
}
