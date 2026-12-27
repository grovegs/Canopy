using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace GroveGames.Canopy.App.Workspaces;

// Finds a game in a list by its name and engine. Out of the way as long as the list is short.
internal sealed class GameFilter : StackPanel
{
    private const int MinGames = 6;

    private readonly TextBox _search;
    private readonly WrapPanel _choices;
    private ImmutableArray<string> _engines;
    private string _engine;

    public event Action? Changed;

    public GameFilter()
    {
        _engines = [];
        _engine = string.Empty;
        _search = new TextBox { PlaceholderText = "Search", CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8) };
        _choices = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        Spacing = 8;
        IsVisible = false;
        Children.AddRange([_search, _choices]);
        _search.TextChanged += (_, _) => Changed?.Invoke();
    }

    public void Clear()
    {
        _engine = string.Empty;
        _search.Text = string.Empty;
        ShowChoices();
    }

    // The names of the engines, one for each game.
    public void Show(IReadOnlyList<string> games)
    {
        IsVisible = games.Count >= MinGames;
        var engines = games.Where(static name => name.Length > 0).Distinct().Order(StringComparer.Ordinal).ToImmutableArray();

        if (engines.SequenceEqual(_engines))
        {
            return;
        }

        _engines = engines;
        _engine = engines.Contains(_engine) ? _engine : string.Empty;
        ShowChoices();
    }

    public bool Matches(string engine, params ReadOnlySpan<string> names)
    {
        if (!IsVisible)
        {
            return true;
        }

        if (_engine.Length > 0 && engine != _engine)
        {
            return false;
        }

        var text = Fold(_search.Text?.Trim() ?? string.Empty);

        foreach (var name in names)
        {
            if (Fold(name).Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // Without culture data the Turkish letters are not the same as "i" to .NET.
    private static string Fold(string text)
    {
        return text.Replace('İ', 'i').Replace('ı', 'i');
    }

    private void ShowChoices()
    {
        _choices.Children.Clear();
        _choices.IsVisible = _engines.Length > 1;
        AddChoice("All", string.Empty);

        foreach (var engine in _engines)
        {
            AddChoice(engine, engine);
        }
    }

    private void AddChoice(string label, string engine)
    {
        var button = new Button { Content = label };
        button.Classes.Add("pill");
        button.Classes.Set("selected", engine == _engine);
        button.Click += (_, _) => Choose(engine);
        _choices.Children.Add(button);
    }

    private void Choose(string engine)
    {
        _engine = engine;
        ShowChoices();
        Changed?.Invoke();
    }
}
