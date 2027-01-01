using Avalonia;
using Avalonia.Controls;

namespace GroveGames.Canopy.App.Chats;

internal sealed class FirstFitPanel : Panel
{
    private Control? _shown;

    public Control? Shown => _shown;

    protected override Size MeasureOverride(Size availableSize)
    {
        _shown = null;

        foreach (var child in Children)
        {
            child.Measure(availableSize.WithWidth(double.PositiveInfinity));

            if (_shown is null && child.DesiredSize.Width <= availableSize.Width)
            {
                _shown = child;
            }
        }

        if (_shown is null && Children.Count > 0)
        {
            _shown = Children[^1];
            _shown.Measure(availableSize);
        }

        return _shown?.DesiredSize ?? default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in Children)
        {
            child.Arrange(child == _shown ? new Rect(finalSize) : default);
        }

        return finalSize;
    }
}
