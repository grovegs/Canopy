using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace GroveGames.Canopy.Desktop.Chats;

internal sealed class MarkdownView : StackPanel
{
    private static readonly FontFamily s_codeFont = new("Menlo, Consolas, monospace");

    private readonly List<MarkdownBlock> _shown;
    private readonly List<MarkdownBlock> _parsed;

    public MarkdownView()
    {
        _shown = [];
        _parsed = [];
        Spacing = 8;
    }

    // While a reply streams in, only its last block changes, so the blocks before it keep their controls.
    public void SetText(string text)
    {
        _parsed.Clear();
        MarkdownParser.Parse(text, _parsed);

        var same = 0;

        while (same < _parsed.Count && same < _shown.Count && _parsed[same].Equals(_shown[same]))
        {
            same++;
        }

        Children.RemoveRange(same, Children.Count - same);
        _shown.RemoveRange(same, _shown.Count - same);

        for (var i = same; i < _parsed.Count; i++)
        {
            _shown.Add(_parsed[i]);
            Children.Add(CreateBlock(_parsed[i]));
        }
    }

    private static Control CreateBlock(MarkdownBlock block)
    {
        if (block.Kind == MarkdownBlockKind.Code)
        {
            return CreateCode(block.Text);
        }

        var text = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 21 };
        AddInlines(text.Inlines!, block.Text);

        if (block.Kind == MarkdownBlockKind.Heading)
        {
            text.FontWeight = FontWeight.SemiBold;
            text.FontSize = 16;
        }

        return text;
    }

    private static Border CreateCode(string code)
    {
        var text = new SelectableTextBlock { Text = code, FontFamily = s_codeFont, FontSize = 12, Margin = new Thickness(12, 10) };
        var border = new Border
        {
            Child = new ScrollViewer { Content = text, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto },
        };
        border.Classes.Add("code");
        return border;
    }

    private static void AddInlines(InlineCollection inlines, string text)
    {
        var rest = text.AsSpan();

        while (!rest.IsEmpty)
        {
            var start = rest.IndexOfAny('`', '*');

            if (start < 0)
            {
                break;
            }

            var marker = rest[start..].StartsWith("**") ? "**" : rest[start] == '`' ? "`" : null;
            var length = marker is null ? -1 : rest[(start + marker.Length)..].IndexOf(marker);

            if (marker is null || length <= 0)
            {
                var skipped = start + (marker?.Length ?? 1);
                inlines.Add(new Run(rest[..skipped].ToString()));
                rest = rest[skipped..];
                continue;
            }

            if (start > 0)
            {
                inlines.Add(new Run(rest[..start].ToString()));
            }

            var run = new Run(rest.Slice(start + marker.Length, length).ToString());

            if (marker == "`")
            {
                run.FontFamily = s_codeFont;
                run.FontSize = 12.5;
            }
            else
            {
                run.FontWeight = FontWeight.SemiBold;
            }

            inlines.Add(run);
            rest = rest[(start + length + (2 * marker.Length))..];
        }

        if (!rest.IsEmpty)
        {
            inlines.Add(new Run(rest.ToString()));
        }
    }
}
