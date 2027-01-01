using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace GroveGames.Canopy.App.Chats;

internal sealed class MessagesPanel : Panel
{
    public const double EndDistance = 40;

    public static readonly StyledProperty<double> SpacingProperty = StackPanel.SpacingProperty.AddOwner<MessagesPanel>();

    private const double UnknownViewport = 1200;
    private const double Ahead = 0.5;

    private static readonly TimeSpan s_slice = TimeSpan.FromMilliseconds(4);
    private static readonly AttachedProperty<double> s_measuredWidthProperty = AvaloniaProperty.RegisterAttached<MessagesPanel, Control, double>("MeasuredWidth");

    private readonly TimeProvider _timeProvider;
    private ScrollViewer? _scroller;
    private double _width;
    private bool _hasOld;
    private bool _isCatchingUp;
    private bool _isChecking;

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    public MessagesPanel()
        : this(TimeProvider.System)
    {
    }

    internal MessagesPanel(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _timeProvider = timeProvider;
        Children.CollectionChanged += OnChildrenChanged;
    }

    internal bool IsCurrent(Control child)
    {
        return child.GetValue(s_measuredWidthProperty) == _width;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _scroller = this.FindAncestorOfType<ScrollViewer>();

        if (_scroller is null)
        {
            return;
        }

        _scroller.ScrollChanged += OnScrollChanged;

        foreach (var child in Children)
        {
            _scroller.RegisterAnchorCandidate(child);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        if (_scroller is null)
        {
            return;
        }

        _scroller.ScrollChanged -= OnScrollChanged;

        foreach (var child in Children)
        {
            _scroller.UnregisterAnchorCandidate(child);
        }

        _scroller = null;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _width = availableSize.Width;
        MeasureNear();

        var width = 0.0;
        var height = Math.Max(0, Children.Count - 1) * Spacing;
        _hasOld = false;

        foreach (var child in Children)
        {
            if (IsCurrent(child))
            {
                width = Math.Max(width, child.DesiredSize.Width);
            }
            else
            {
                _hasOld = true;
            }

            height += child.DesiredSize.Height;
        }

        if (_hasOld)
        {
            CatchUp();
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var top = 0.0;

        foreach (var child in Children)
        {
            var height = child.DesiredSize.Height;
            child.Arrange(new Rect(0, top, IsCurrent(child) ? finalSize.Width : child.GetValue(s_measuredWidthProperty), height));
            top += height + Spacing;
        }

        return finalSize;
    }

    private void MeasureNear()
    {
        if (Children.Count == 0)
        {
            return;
        }

        var viewport = _scroller is { Viewport.Height: > 0 and var known } ? known : UnknownViewport;
        var anchor = FindAnchor(out var isAtEnd);
        var below = isAtEnd ? 0 : viewport * (1 + Ahead);
        var above = isAtEnd ? viewport * (1 + Ahead) : viewport * Ahead;

        for (var i = anchor; i < Children.Count; i++)
        {
            if (below > 0 || i == anchor)
            {
                MeasureNow(Children[i]);
                below -= Children[i].DesiredSize.Height + Spacing;
            }
            else
            {
                MeasureLater(Children[i]);
            }
        }

        above -= isAtEnd ? Children[anchor].DesiredSize.Height : 0;

        for (var i = anchor - 1; i >= 0; i--)
        {
            if (above > 0)
            {
                MeasureNow(Children[i]);
                above -= Children[i].DesiredSize.Height + Spacing;
            }
            else
            {
                MeasureLater(Children[i]);
            }
        }
    }

    private int FindAnchor(out bool isAtEnd)
    {
        isAtEnd = _scroller is null || _scroller.Offset.Y + _scroller.Viewport.Height >= _scroller.Extent.Height - EndDistance;

        if (isAtEnd)
        {
            return Children.Count - 1;
        }

        var top = _scroller!.Offset.Y - Margin.Top;

        for (var i = 0; i < Children.Count; i++)
        {
            if (Children[i].Bounds.Bottom > top)
            {
                return i;
            }
        }

        return Children.Count - 1;
    }

    private void MeasureNow(Control child)
    {
        (child as LateMessage)?.Load();
        child.SetValue(s_measuredWidthProperty, _width);
        child.Measure(new Size(_width, double.PositiveInfinity));
    }

    private void MeasureLater(Control child)
    {
        var width = child.GetValue(s_measuredWidthProperty);

        if (width == 0 && child is not LateMessage)
        {
            MeasureNow(child);
            return;
        }

        child.Measure(new Size(width == 0 ? _width : width, double.PositiveInfinity));
    }

    private void CatchUp()
    {
        if (!_isCatchingUp)
        {
            _isCatchingUp = true;
            Dispatcher.Post(MeasureOld, DispatcherPriority.Background);
        }
    }

    private void MeasureOld()
    {
        _isCatchingUp = false;

        if (_scroller is null || !IsEffectivelyVisible)
        {
            return;
        }

        var start = _timeProvider.GetTimestamp();

        for (var i = Children.Count - 1; i >= 0; i--)
        {
            if (IsCurrent(Children[i]))
            {
                continue;
            }

            MeasureNow(Children[i]);
            InvalidateMeasure();

            if (_timeProvider.GetElapsedTime(start) >= s_slice)
            {
                return;
            }
        }
    }

    private void CheckNear()
    {
        _isChecking = false;

        if (!_hasOld || _scroller is null)
        {
            return;
        }

        var top = _scroller.Offset.Y - Margin.Top;
        var bottom = top + _scroller.Viewport.Height;

        foreach (var child in Children)
        {
            if (child.Bounds.Bottom > top && child.Bounds.Y < bottom && !IsCurrent(child))
            {
                InvalidateMeasure();
                return;
            }
        }
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (_hasOld && !_isChecking)
        {
            _isChecking = true;
            Dispatcher.Post(CheckNear, DispatcherPriority.Loaded);
        }
    }

    private void OnChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_scroller is null)
        {
            return;
        }

        foreach (Control child in e.OldItems ?? Array.Empty<Control>())
        {
            _scroller.UnregisterAnchorCandidate(child);
        }

        foreach (Control child in e.NewItems ?? Array.Empty<Control>())
        {
            _scroller.RegisterAnchorCandidate(child);
        }
    }
}
