using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Input;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Desktop.Games;

// Chooses the size of the game. The list is the same in every project.
internal sealed class GameSizeMenu : UserControl
{
    private readonly StackPanel _items;
    private readonly TextBox _text;
    private readonly TextBlock _error;

    public event Action<GameSize>? SizeChosen;
    public event Action<GameSize>? AddChosen;
    public event Action<GameSize>? RemoveChosen;

    public GameSizeMenu()
    {
        _items = new StackPanel { Spacing = 2 };
        _text = new TextBox { PlaceholderText = "1080x1920" };
        _error = new TextBlock { Text = "Write a size from 64 to 8192, such as 1080x1920.", TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
        _error.Classes.Add("secondary");
        var add = new Button { Content = "Add" };
        add.Click += (_, _) => Add();
        _text.KeyDown += OnKeyDown;
        Grid.SetColumn(add, 1);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6, Children = { _text, add } };
        var title = new TextBlock { Text = "Game size", Margin = new Avalonia.Thickness(8, 2, 8, 0), FontSize = 12 };
        title.Classes.Add("secondary");
        Width = 240;
        Content = new StackPanel { Spacing = 6, Children = { title, _items, new Separator(), row, _error } };
    }

    public static string Describe(GameSize size)
    {
        return size.IsEmpty ? "Automatic" : $"{size.Width} × {size.Height}";
    }

    public void Show(ImmutableArray<GameSize> sizes, GameSize selected)
    {
        _error.IsVisible = false;
        _items.Children.Clear();
        _items.Children.Add(MenuRow.Create(Describe(default), "Fits the window", selected.IsEmpty, () => SizeChosen?.Invoke(default)));

        foreach (var size in sizes)
        {
            _items.Children.Add(MenuRow.Create(Describe(size), string.Empty, size == selected, () => SizeChosen?.Invoke(size), () => RemoveChosen?.Invoke(size)));
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Add();
        }
    }

    private void Add()
    {
        if (!GameSize.TryParse(_text.Text, out var size))
        {
            _error.IsVisible = true;
            return;
        }

        _text.Text = string.Empty;
        AddChosen?.Invoke(size);
    }
}
