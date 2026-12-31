using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace GroveGames.Canopy.App;

internal static class MenuRow
{
    public static Control Create(string label, string details, bool isSelected, Action action, Action? remove = null, string description = "")
    {
        var mark = new Decorator { Child = isSelected ? Icons.Create(Icons.Check) : null };
        mark.Classes.Add("mark");
        var name = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis };
        var text = new StackPanel { Spacing = 2, Children = { name } };

        if (description.Length > 0)
        {
            var explanation = new TextBlock { Text = description, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            explanation.Classes.Add("secondary");
            text.Children.Add(explanation);
        }

        var more = new TextBlock { Text = details, Margin = new Thickness(12, 0, 0, 0) };
        more.Classes.Add("secondary");
        Grid.SetColumn(text, 1);
        Grid.SetColumn(more, 2);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { mark, text, more } };
        var button = new Button { Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        button.Classes.Add("menu");
        button.Click += (_, _) => action();

        if (remove is null)
        {
            return button;
        }

        var removeButton = new Button { Content = Icons.Create(Icons.Cross), Padding = new Thickness(6), VerticalAlignment = VerticalAlignment.Center };
        removeButton.Classes.Add("quiet");
        ToolTip.SetTip(removeButton, $"Remove {label}");
        AutomationProperties.SetName(removeButton, $"Remove {label}");
        removeButton.Click += (_, _) => remove();
        Grid.SetColumn(removeButton, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { button, removeButton } };
    }
}
