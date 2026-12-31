using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace GroveGames.Canopy.App.Motions;

internal sealed class Overlay
{
    public const double SmallMenuScale = 0.6;

    private const double SmallScale = 0.96;
    private static readonly TimeSpan s_opening = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan s_closing = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan s_sliding = TimeSpan.FromMilliseconds(300);

    private readonly Control _panel;
    private readonly Control _content;
    private readonly OverlayKind _kind;
    private CancellationTokenSource? _leaving;
    private bool _isOpen;

    public bool IsOpen => _isOpen;

    public Overlay(Control panel, Control content, OverlayKind kind)
    {
        ArgumentNullException.ThrowIfNull(panel);
        ArgumentNullException.ThrowIfNull(content);

        _panel = panel;
        _content = content;
        _kind = kind;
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
            var away = _kind == OverlayKind.Sheet ? new Vector3D(0, _content.Bounds.Height, 0) : new Vector3D(_content.Bounds.Width, 0, 0);
            motion.Move(_content, isOpening ? away : default, isOpening ? default : away, duration);
        }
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
