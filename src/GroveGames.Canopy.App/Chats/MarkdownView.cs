using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace GroveGames.Canopy.App.Chats;

internal sealed class MarkdownView : StackPanel
{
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

        if (same == _shown.Count - 1 && same < _parsed.Count && _parsed[same].Kind == MarkdownBlockKind.Code && Children[same] is CodeView code)
        {
            code.SetText(_parsed[same].Text);
            _shown[same] = _parsed[same];
            same++;
        }

        Children.RemoveRange(same, Children.Count - same);
        _shown.RemoveRange(same, _shown.Count - same);

        for (var i = same; i < _parsed.Count; i++)
        {
            _shown.Add(_parsed[i]);
            Children.Add(CreateBlock(_parsed[i]));
        }

        for (var i = 0; i < Children.Count - 1; i++)
        {
            (Children[i] as CodeView)?.Complete();
        }
    }

    // Nothing will be added to the text.
    public void Complete()
    {
        if (Children.Count > 0)
        {
            (Children[^1] as CodeView)?.Complete();
        }
    }

    private static Control CreateBlock(MarkdownBlock block)
    {
        if (block.Kind == MarkdownBlockKind.Code)
        {
            var code = new CodeView();
            code.SetText(block.Text);
            return code;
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
                run.FontFamily = CodeView.CodeFont;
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
