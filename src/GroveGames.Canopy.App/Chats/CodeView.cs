using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace GroveGames.Canopy.App.Chats;

// Laying out code takes longer the more there is, on the thread that also draws the game.
// So code that is still being written is in parts, and only the last one changes.
internal sealed class CodeView : Border
{
    public static readonly FontFamily CodeFont = new("Menlo, Consolas, monospace");

    private const int LinesInPart = 40;

    private readonly StackPanel _parts;
    private string _text;
    private int _lastStart;

    public CodeView()
    {
        _parts = new StackPanel { Margin = new Thickness(12, 10) };
        _text = string.Empty;
        Child = new ScrollViewer { Content = _parts, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        Classes.Add("code");
    }

    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (_parts.Children.Count == 0 || !text.StartsWith(_text, StringComparison.Ordinal))
        {
            _parts.Children.Clear();
            _parts.Children.Add(CreatePart());
            _lastStart = 0;
        }

        _text = text;

        while (FindEnd(text.AsSpan(_lastStart)) is > 0 and var length)
        {
            ShowLast(text.Substring(_lastStart, length));
            _parts.Children.Add(CreatePart());
            _lastStart += length + 1;
        }

        ShowLast(text[_lastStart..]);
    }

    // One text again, so that the user can select all of it.
    public void Complete()
    {
        if (_parts.Children.Count <= 1)
        {
            return;
        }

        _parts.Children.Clear();
        _parts.Children.Add(CreatePart());
        _lastStart = 0;
        ShowLast(_text);
    }

    private static SelectableTextBlock CreatePart()
    {
        var text = new SelectableTextBlock { FontFamily = CodeFont };
        text.Classes.Add("code");
        return text;
    }

    // Where a full part ends. Zero when there is not enough text for one and a line after it.
    private static int FindEnd(ReadOnlySpan<char> text)
    {
        var end = -1;

        for (var i = 0; i < LinesInPart; i++)
        {
            var next = text[(end + 1)..].IndexOf('\n');

            if (next < 0)
            {
                return 0;
            }

            end += next + 1;
        }

        return end;
    }

    private void ShowLast(string text)
    {
        ((SelectableTextBlock)_parts.Children[^1]).Text = text;
    }
}
