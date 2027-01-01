using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Workspaces;

internal static class StartRows
{
    public static Button CreateProject(RecentProject project, string place, bool isOpening, Action action)
    {
        var path = new TextBlock { Text = place, FontSize = 11, TextTrimming = TextTrimming.PrefixCharacterEllipsis };
        path.Classes.Add("secondary");
        var button = CreateButton(CreateText(project, path, isOpening), action);
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Classes.Add("row");
        return button;
    }

    public static Button CreateButton(object content, Action action)
    {
        var button = new Button { Content = content, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Click += (_, _) => action();
        return button;
    }

    private static Grid CreateText(RecentProject project, TextBlock path, bool isOpening)
    {
        var text = new StackPanel { Spacing = 2, Children = { new TextBlock { Text = project.Name, TextTrimming = TextTrimming.CharacterEllipsis }, path } };
        Grid.SetColumn(text, 1);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { text } };

        if (isOpening)
        {
            var waiting = new Spinner { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            waiting.Classes.Add("late");
            Grid.SetColumn(waiting, 2);
            row.Children.Add(waiting);
        }

        if (project.EngineIcon.Length > 0)
        {
            var icon = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(project.EngineIcon), Width = 16, Height = 16, StrokeThickness = 1.3, StrokeJoin = PenLineJoin.Round, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            icon.Classes.Add("icon");
            ToolTip.SetTip(icon, project.EngineName);
            row.Children.Add(icon);
        }

        return row;
    }
}
