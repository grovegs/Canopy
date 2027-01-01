using Avalonia;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;

namespace GroveGames.Canopy.App.Motions;

internal sealed class SwipeRecognizer : GestureRecognizer
{
    private const double StartDistance = 12;
    private const double SpeedTime = 40;
    private const ulong RestTime = 80;

    private readonly bool _isHorizontal;
    private readonly Func<object?, bool> _canStart;
    private readonly Func<bool> _start;
    private IPointer? _pointer;
    private Point _from;
    private double _distance;
    private double _speed;
    private ulong _time;
    private bool _isSwiping;

    public event Action<double>? Moved;
    public event Action<double>? Released;
    public event Action? Cancelled;

    public SwipeRecognizer(bool isHorizontal, Func<object?, bool> canStart, Func<bool> start)
    {
        ArgumentNullException.ThrowIfNull(canStart);
        ArgumentNullException.ThrowIfNull(start);

        _isHorizontal = isHorizontal;
        _canStart = canStart;
        _start = start;
    }

    protected override void PointerPressed(PointerPressedEventArgs e)
    {
        if (_pointer is not null || e.Pointer.Type == PointerType.Mouse || !_canStart(e.Source))
        {
            return;
        }

        _pointer = e.Pointer;
        _from = e.GetPosition(null);
        _isSwiping = false;
    }

    protected override void PointerMoved(PointerEventArgs e)
    {
        if (e.Pointer != _pointer)
        {
            return;
        }

        var moved = e.GetPosition(null) - _from;
        var (along, across) = _isHorizontal ? (moved.X, moved.Y) : (moved.Y, moved.X);

        if (!_isSwiping)
        {
            if (Math.Max(Math.Abs(along), Math.Abs(across)) < StartDistance)
            {
                return;
            }

            if (Math.Abs(along) <= Math.Abs(across) || (_isHorizontal && along < 0) || !_start())
            {
                _pointer = null;
                return;
            }

            _isSwiping = true;
            _from = e.GetPosition(null);
            _distance = 0;
            _speed = 0;
            _time = e.Timestamp;
            Capture(e.Pointer);
            e.PreventGestureRecognition();
            return;
        }

        e.PreventGestureRecognition();

        if (e.Timestamp > _time)
        {
            var elapsed = (double)(e.Timestamp - _time);
            var weight = 1 - Math.Exp(-elapsed / SpeedTime);
            _speed += (((along - _distance) * 1000 / elapsed) - _speed) * weight;
            _time = e.Timestamp;
        }

        _distance = along;
        Moved?.Invoke(along);
    }

    protected override void PointerReleased(PointerReleasedEventArgs e)
    {
        if (e.Pointer != _pointer)
        {
            return;
        }

        _pointer = null;

        if (_isSwiping)
        {
            _isSwiping = false;
            e.PreventGestureRecognition();
            Released?.Invoke(e.Timestamp - _time > RestTime ? 0 : _speed);
        }
    }

    protected override void PointerCaptureLost(IPointer pointer)
    {
        if (pointer != _pointer)
        {
            return;
        }

        _pointer = null;

        if (_isSwiping)
        {
            _isSwiping = false;
            Cancelled?.Invoke();
        }
    }
}
