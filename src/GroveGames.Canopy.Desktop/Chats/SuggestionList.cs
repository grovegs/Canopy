using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Desktop.Chats;

// Offers commands of the agent after a slash and files of the project after an at sign.
// The input keeps the focus, so the keys come from there.
internal sealed class SuggestionList : StackPanel
{
    private const int MaxShown = 8;

    private readonly IWorkspace _workspace;
    private readonly TextBox _input;
    private ImmutableArray<Suggestion> _suggestions;
    private int _selected;
    private int _start;
    private int _version;

    public SuggestionList(IWorkspace workspace, TextBox input)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(input);

        _workspace = workspace;
        _input = input;
        _suggestions = [];
        IsVisible = false;
        Margin = new Thickness(0, 0, 0, 6);
        input.PropertyChanged += OnInputChanged;
    }

    // Returns true when the key was for the list.
    public bool Handle(Key key)
    {
        if (!IsVisible)
        {
            return false;
        }

        switch (key)
        {
            case Key.Down:
                Select((_selected + 1) % _suggestions.Length);
                return true;
            case Key.Up:
                Select((_selected + _suggestions.Length - 1) % _suggestions.Length);
                return true;
            case Key.Escape:
                Close();
                return true;
            case Key.Tab:
                Accept(_suggestions[_selected]);
                return true;
            case Key.Enter when _suggestions[_selected].Text != GetWord():
                Accept(_suggestions[_selected]);
                return true;
            default:
                return false;
        }
    }

    private void OnInputChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextBox.TextProperty || e.Property == TextBox.CaretIndexProperty)
        {
            _ = UpdateAsync();
        }
    }

    // The word before the caret.
    private string GetWord()
    {
        var text = _input.Text ?? string.Empty;
        var caret = Math.Min(_input.CaretIndex, text.Length);
        _start = caret;

        while (_start > 0 && !char.IsWhiteSpace(text[_start - 1]))
        {
            _start--;
        }

        return text[_start..caret];
    }

    private async Task UpdateAsync()
    {
        var version = ++_version;
        var word = GetWord();
        ImmutableArray<Suggestion> found = [];

        // Only a message that starts with a command is one.
        if (_start == 0 && word.StartsWith('/'))
        {
            found = Find(await _workspace.GetCommandsAsync(), word[1..]);
        }
        else if (word.StartsWith('@'))
        {
            found = [.. (await _workspace.FindFilesAsync(word[1..])).Select(CreateFile)];
        }

        // The user has typed on, and another round is on its way.
        if (version == _version)
        {
            Show(found);
        }
    }

    private static ImmutableArray<Suggestion> Find(ImmutableArray<Host.Agents.AgentCommand> commands, string text)
    {
        return
        [
            .. commands
                .Where(command => command.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
                .OrderBy(command => command.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .Take(MaxShown)
                .Select(static command => new Suggestion("/" + command.Name, "/" + command.Name, command.Description)),
        ];
    }

    private static Suggestion CreateFile(string path)
    {
        var text = path.Contains(' ') ? $"@\"{path}\"" : "@" + path;
        return new Suggestion(text, Path.GetFileName(path), Path.GetDirectoryName(path) ?? string.Empty);
    }

    private void Show(ImmutableArray<Suggestion> suggestions)
    {
        _suggestions = suggestions;
        Children.Clear();

        foreach (var suggestion in suggestions)
        {
            var label = new TextBlock { Text = suggestion.Label };
            var details = new TextBlock { Text = suggestion.Details, Margin = new Thickness(12, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 };
            details.Classes.Add("secondary");
            Grid.SetColumn(details, 1);
            var row = new Button
            {
                Content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { label, details } },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Focusable = false,
            };
            row.Classes.Add("menu");
            row.Click += (_, _) => Accept(suggestion);
            Children.Add(row);
        }

        IsVisible = !suggestions.IsEmpty;
        Select(0);
    }

    private void Select(int index)
    {
        _selected = index;

        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].Classes.Set("selected", i == index);
        }
    }

    private void Close()
    {
        _version++;
        Show([]);
    }

    private void Accept(Suggestion suggestion)
    {
        var text = _input.Text ?? string.Empty;
        var end = Math.Min(_input.CaretIndex, text.Length);
        GetWord();
        var caret = _start + suggestion.Text.Length + 1;
        _input.Text = $"{text[.._start]}{suggestion.Text} {text[end..].TrimStart(' ')}";
        _input.CaretIndex = caret;
        Close();
    }
}
