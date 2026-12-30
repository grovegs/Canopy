using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace GroveGames.Canopy.App.Chats;

internal sealed class ChatScroller : ScrollViewer
{
    private const double GlideDistance = 1.5;
    private static readonly TimeSpan s_glideTime = TimeSpan.FromMilliseconds(300);

    private int _fling;
    private int _stoppedFling;
    private bool _isGliding;
    private TimeSpan? _glideStart;
    private double _glideFrom;
    private double _glideOffset;

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    private double End => Math.Max(0, Extent.Height - Viewport.Height);

    public ChatScroller()
    {
        AddHandler(ScrollGestureInertiaStartingEvent, OnFlingStarting, handledEventsToo: true);
        AddHandler(ScrollGestureEvent, OnScrollGesture, handledEventsToo: true);
        AddHandler(PointerPressedEvent, OnTaken, RoutingStrategies.Tunnel);
        AddHandler(PointerWheelChangedEvent, OnTaken, RoutingStrategies.Tunnel);
    }

    public void GlideToEnd()
    {
        _stoppedFling = _fling;
        _glideStart = null;
        _glideFrom = Math.Max(Offset.Y, End - (Viewport.Height * GlideDistance));
        _glideOffset = Offset.Y;

        if (!_isGliding && TopLevel.GetTopLevel(this) is { } top)
        {
            _isGliding = true;
            top.RequestAnimationFrame(Glide);
        }
    }

    private void Glide(TimeSpan time)
    {
        if (!_isGliding)
        {
            return;
        }

        _glideStart ??= time;
        var left = 1 - Math.Min(1, (time - _glideStart.Value) / s_glideTime);
        _glideOffset = End - ((End - _glideFrom) * left * left * left);
        Offset = Offset.WithY(_glideOffset);

        if (left > 0 && TopLevel.GetTopLevel(this) is { } top)
        {
            top.RequestAnimationFrame(Glide);
        }
        else
        {
            _isGliding = false;
        }
    }

    private void OnFlingStarting(object? sender, ScrollGestureInertiaStartingEventArgs e)
    {
        _fling = e.Id;
    }

    private void OnScrollGesture(object? sender, ScrollGestureEventArgs e)
    {
        if (e.Id != _stoppedFling)
        {
            return;
        }

        e.ShouldEndScrollGesture = true;
        Offset = Offset.WithY(_glideOffset);
    }

    private void OnTaken(object? sender, RoutedEventArgs e)
    {
        _isGliding = false;
    }
}
