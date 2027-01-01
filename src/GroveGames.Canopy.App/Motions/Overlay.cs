using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace GroveGames.Canopy.App.Motions;

internal sealed class Overlay
{
    public const double SmallMenuScale = 0.6;
    public const double SheetReserve = 100;

    private const double SmallScale = 0.96;
    private const double MaxLift = 60;
    private const double FastestLift = 1500;
    private static readonly TimeSpan s_opening = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan s_closing = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan s_sliding = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan s_returning = TimeSpan.FromMilliseconds(350);

    private readonly Control _panel;
    private readonly Control _content;
    private readonly OverlayKind _kind;
    private CancellationTokenSource? _leaving;
    private bool _isOpen;
    private double _pull;
    private double _speed;

    public bool IsOpen => _isOpen;

    private double VisibleLength => _kind == OverlayKind.Sheet ? Length - SheetReserve : Length;
    private double Length => _kind == OverlayKind.Sheet ? _content.Bounds.Height : _content.Bounds.Width;

    public Overlay(Control panel, Control content, OverlayKind kind)
    {
        ArgumentNullException.ThrowIfNull(panel);
        ArgumentNullException.ThrowIfNull(content);

        _panel = panel;
        _content = content;
        _kind = kind;
    }

    public void CloseBySwipe(Action close)
    {
        ArgumentNullException.ThrowIfNull(close);

        var swipe = new SwipeRecognizer(_kind == OverlayKind.Page, source => _isOpen && !IsInTextBox(source), () => _isOpen);
        swipe.Moved += Pull;
        swipe.Released += speed => Release(speed, close);
        swipe.Cancelled += () => SpringBack(0);
        _content.GestureRecognizers.Add(swipe);
    }

    public void Show(bool isOpen)
    {
        if (isOpen)
        {
            Open();
        }
        else
        {
            Close();
        }
    }

    public void Open()
    {
        if (_isOpen)
        {
            return;
        }

        _isOpen = true;
        _leaving?.Cancel();
        _leaving = null;
        _panel.IsHitTestVisible = true;
        _panel.IsVisible = true;

        if (Motion.Find(_panel) is { } motion)
        {
            _panel.UpdateLayout();
            Move(motion, isOpening: true);
        }
        else if (_kind is OverlayKind.Sheet or OverlayKind.Page)
        {
            Motion.Place(_content, default);
        }
    }

    public void Close()
    {
        if (!_isOpen)
        {
            return;
        }

        _isOpen = false;

        if (Motion.Find(_panel) is not { } motion || !_panel.IsEffectivelyVisible)
        {
            _panel.IsVisible = false;
            return;
        }

        _panel.IsHitTestVisible = false;

        if (_panel.IsKeyboardFocusWithin)
        {
            TopLevel.GetTopLevel(_panel)?.FocusManager?.Focus(null);
        }

        Move(motion, isOpening: false);
        _leaving = new CancellationTokenSource();
        Leave(motion, _leaving.Token);
    }

    private void Move(Motion motion, bool isOpening)
    {
        var isSliding = _kind is OverlayKind.Sheet or OverlayKind.Page;
        var duration = isSliding ? s_sliding : isOpening ? s_opening : s_closing;

        if (_kind != OverlayKind.Page)
        {
            motion.Fade(_panel, isOpening ? 0 : 1, isOpening ? 1 : 0, duration);
        }

        if (_kind == OverlayKind.Dialog)
        {
            motion.Resize(_content, new Rect(_content.Bounds.Size).Center, isOpening ? SmallScale : 1, isOpening ? 1 : SmallScale, duration);
        }
        else if (_kind == OverlayKind.Menu && _content != _panel)
        {
            motion.Resize(_content, default, isOpening ? SmallMenuScale : 1, isOpening ? 1 : SmallMenuScale, duration);
        }
        else if (isSliding)
        {
            var away = Along(Length);

            if (!isOpening && _pull != 0)
            {
                motion.Spring(_content, Along(_pull), away, Along(Motion.LimitSpeed(_pull - Length, _speed)), duration);
                return;
            }

            motion.Move(_content, isOpening ? away : default, isOpening ? default : away, duration);
        }
    }

    private void Pull(double distance)
    {
        if (!_isOpen)
        {
            return;
        }

        _pull = distance >= 0 ? distance : _kind == OverlayKind.Sheet ? Elastic.Stretch(distance, MaxLift) : 0;
        Motion.Place(_content, Along(_pull));
    }

    private void Release(double speed, Action close)
    {
        if (!_isOpen)
        {
            return;
        }

        if (Elastic.IsThrownPastHalf(_pull, speed, VisibleLength))
        {
            _speed = speed;
            close();
        }

        if (_isOpen)
        {
            SpringBack(speed);
        }

        _pull = 0;
        _speed = 0;
    }

    private void SpringBack(double speed)
    {
        if (_isOpen && Motion.Find(_panel) is { } motion)
        {
            var limited = _kind == OverlayKind.Sheet ? Math.Clamp(speed, -FastestLift, FastestLift) : Motion.LimitSpeed(_pull, speed);
            motion.Spring(_content, Along(_pull), default, Along(limited), s_returning);
        }
        else if (_isOpen)
        {
            Motion.Place(_content, default);
        }

        _pull = 0;
    }

    private Vector3D Along(double distance)
    {
        return _kind == OverlayKind.Sheet ? new Vector3D(0, distance, 0) : new Vector3D(distance, 0, 0);
    }

    private static bool IsInTextBox(object? source)
    {
        return (source as Visual)?.FindAncestorOfType<TextBox>(includeSelf: true) is not null;
    }

    private async void Leave(Motion motion, CancellationToken cancellationToken)
    {
        try
        {
            await motion.WaitAsync(_panel, _kind is OverlayKind.Sheet or OverlayKind.Page ? s_sliding : s_closing, cancellationToken);
            _panel.IsVisible = false;
        }
        catch (OperationCanceledException)
        {
        }
    }
}
