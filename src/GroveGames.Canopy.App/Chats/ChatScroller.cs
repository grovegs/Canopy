using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace GroveGames.Canopy.App.Chats;

internal sealed class ChatScroller : ScrollViewer
{
    private const double ShortestGlide = 0.3;
    private const double LongestGlide = 0.7;
    private const double GlideSpeed = 12000;
    private const double Stiffness = 14;
    private const double Resistance = 0.55;
    private const double FastestBounce = 3000;

    private readonly TimeProvider _timeProvider;
    private readonly Action<Action<TimeSpan>>? _requestFrame;
    private readonly TranslateTransform _shift;
    private int _fling;
    private int _stoppedFling;
    private long _flingStart;
    private double _flingSpeed;
    private double _held;
    private double _pull;
    private bool _hasMoved;
    private bool _isGliding;
    private TimeSpan? _glideStart;
    private double _glideFrom;
    private double _glideTime;
    private bool _isBouncing;
    private TimeSpan? _bounceStart;
    private double _bounceFrom;
    private double _bounceSpeed;

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    internal double Shift => -_shift.Y;

    private double End => Math.Max(0, Extent.Height - Viewport.Height);

    public ChatScroller()
        : this(TimeProvider.System, null)
    {
    }

    internal ChatScroller(TimeProvider timeProvider, Action<Action<TimeSpan>>? requestFrame)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _timeProvider = timeProvider;
        _requestFrame = requestFrame;
        _shift = new TranslateTransform();
        AddHandler(ScrollGestureInertiaStartingEvent, OnFlingStarting, handledEventsToo: true);
        AddHandler(ScrollGestureEvent, OnScrollGesture, handledEventsToo: true);
        AddHandler(ScrollGestureEndedEvent, OnReleased, handledEventsToo: true);
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
    }

    public void GlideToEnd()
    {
        StopFling();
        _glideStart = null;
        _glideFrom = Offset.Y;
        _glideTime = Math.Clamp((End - Offset.Y) / GlideSpeed, ShortestGlide, LongestGlide);

        if (!_isGliding)
        {
            _isGliding = RequestFrame(Glide);
        }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        if (e.NameScope.Find<ScrollContentPresenter>("PART_ContentPresenter") is not { } presenter)
        {
            return;
        }

        foreach (var recognizer in presenter.GestureRecognizers.OfType<ScrollGestureRecognizer>().ToArray())
        {
            presenter.GestureRecognizers.Remove(recognizer);
        }

        presenter.GestureRecognizers.Add(new ScrollGestureRecognizer { CanVerticallyScroll = true, IsScrollInertiaEnabled = true });
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == OffsetProperty)
        {
            _hasMoved = true;
        }
        else if (change.Property == ContentProperty && Content is Visual content)
        {
            content.RenderTransform = _shift;
        }
    }

    private void Glide(TimeSpan time)
    {
        if (!_isGliding)
        {
            return;
        }

        _glideStart ??= time;
        var left = 1 - Math.Min(1, (time - _glideStart.Value).TotalSeconds / _glideTime);
        _held = End - ((End - _glideFrom) * left * left * left);
        Offset = Offset.WithY(_held);

        _isGliding = left > 0 && RequestFrame(Glide);
    }

    private void Bounce(double speed)
    {
        _pull = 0;
        _bounceStart = null;
        _bounceFrom = Shift;
        _bounceSpeed = Math.Clamp(speed, -FastestBounce, FastestBounce);

        if (!_isBouncing)
        {
            _isBouncing = RequestFrame(MoveBack);
        }
    }

    private void MoveBack(TimeSpan time)
    {
        if (!_isBouncing)
        {
            return;
        }

        _bounceStart ??= time;
        var elapsed = (time - _bounceStart.Value).TotalSeconds;
        var shift = (_bounceFrom + ((_bounceSpeed + (Stiffness * _bounceFrom)) * elapsed)) * Math.Exp(-Stiffness * elapsed);

        if ((elapsed > 1 / Stiffness && Math.Abs(shift) < 0.5) || !RequestFrame(MoveBack))
        {
            _isBouncing = false;
            _shift.Y = 0;
            return;
        }

        _shift.Y = -shift;
    }

    private bool RequestFrame(Action<TimeSpan> frame)
    {
        if (_requestFrame is not null)
        {
            _requestFrame(frame);
            return true;
        }

        if (TopLevel.GetTopLevel(this) is not { } top)
        {
            return false;
        }

        top.RequestAnimationFrame(frame);
        return true;
    }

    private void StopFling()
    {
        _stoppedFling = _fling;
        _held = Offset.Y;
    }

    private double Stretch(double pull)
    {
        var height = Math.Max(1, Viewport.Height);
        return Math.CopySign(height * (1 - (1 / ((Math.Abs(pull) * Resistance / height) + 1))), pull);
    }

    private double Unstretch(double shift)
    {
        var height = Math.Max(1, Viewport.Height);
        var size = Math.Min(Math.Abs(shift), height * 0.9);
        return Math.CopySign(height * size / (height - size) / Resistance, shift);
    }

    private void OnFlingStarting(object? sender, ScrollGestureInertiaStartingEventArgs e)
    {
        _fling = e.Id;
        _flingSpeed = e.Inertia.Y;
        _flingStart = _timeProvider.GetTimestamp();

        if (_pull != 0)
        {
            StopFling();
            Bounce(0);
        }
    }

    private void OnScrollGesture(object? sender, ScrollGestureEventArgs e)
    {
        var hasMoved = _hasMoved;
        _hasMoved = false;

        if (e.Id == _stoppedFling)
        {
            e.Handled = true;
            e.ShouldEndScrollGesture = true;
            Offset = Offset.WithY(_held);
            return;
        }

        var delta = e.Delta.Y;

        if (_isBouncing)
        {
            _isBouncing = false;
            _pull = Unstretch(Shift);
        }

        if (_pull == 0)
        {
            if (hasMoved || !(delta > 0 ? Offset.Y >= End : delta < 0 && Offset.Y <= 0))
            {
                return;
            }

            e.Handled = true;

            if (e.Id == _fling)
            {
                e.ShouldEndScrollGesture = true;
                StopFling();
                Bounce(_flingSpeed * Math.Pow(ScrollGestureRecognizer.InertialResistance, _timeProvider.GetElapsedTime(_flingStart).TotalSeconds));
                return;
            }

            _pull = delta;
        }
        else
        {
            var edge = _pull > 0 ? End : 0;
            var next = _pull + delta;
            var isPastEdge = next * _pull > 0;
            e.Handled = true;
            Offset = Offset.WithY(isPastEdge ? edge : Math.Clamp(edge + next, 0, End));
            _pull = isPastEdge ? next : 0;
        }

        _hasMoved = false;
        _shift.Y = -Stretch(_pull);
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        _isGliding = false;
        _hasMoved = false;
    }

    private void OnReleased(object? sender, ScrollGestureEndedEventArgs e)
    {
        if (_pull != 0)
        {
            Bounce(0);
        }
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        _isGliding = false;
    }
}
