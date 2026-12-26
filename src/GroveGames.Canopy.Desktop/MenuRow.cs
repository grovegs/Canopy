using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace GroveGames.Canopy.Desktop;

// One line of a menu: a mark, a name, a few words about it and, when it can be removed, a button for that.
internal static class MenuRow
{
    public static Control Create(string label, string details, bool isSelected, Action action, Action? remove = null)
    {
        var mark = new TextBlock { Text = isSelected ? "✓" : string.Empty, Width = 20 };
        var name = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis };
        var more = new TextBlock { Text = details, Margin = new Thickness(12, 0, 0, 0) };
        more.Classes.Add("secondary");
        Grid.SetColumn(name, 1);
        Grid.SetColumn(more, 2);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { mark, name, more } };
        var button = new Button { Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        button.Classes.Add("menu");
        button.Click += (_, _) => action();

        if (remove is null)
        {
            return button;
        }

        var removeButton = new Button { Content = "✕", FontSize = 10, VerticalAlignment = VerticalAlignment.Center };
        removeButton.Classes.Add("quiet");
        ToolTip.SetTip(removeButton, $"Remove {label}");
        removeButton.Click += (_, _) => remove();
        Grid.SetColumn(removeButton, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { button, removeButton } };
    }
}
