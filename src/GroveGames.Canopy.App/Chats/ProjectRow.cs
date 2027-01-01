using Avalonia;
using Avalonia.Controls;

namespace GroveGames.Canopy.App.Chats;

internal sealed class ProjectRow : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        var (project, choices) = (Children[0], Children[1]);
        project.Measure(availableSize);
        var needed = project is Decorator { Child: ProjectLabel label } ? label.NeededWidth + project.Margin.Left + project.Margin.Right : 0;
        choices.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - needed)));
        project.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - choices.DesiredSize.Width)));
        var width = double.IsInfinity(availableSize.Width) ? project.DesiredSize.Width + choices.DesiredSize.Width : availableSize.Width;
        return new Size(width, Math.Max(project.DesiredSize.Height, choices.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = Math.Min(Children[1].DesiredSize.Width, finalSize.Width);
        Children[0].Arrange(new Rect(0, 0, finalSize.Width - width, finalSize.Height));
        Children[1].Arrange(new Rect(finalSize.Width - width, 0, width, finalSize.Height));
        return finalSize;
    }
}
