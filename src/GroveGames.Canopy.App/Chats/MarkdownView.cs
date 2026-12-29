using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace GroveGames.Canopy.App.Chats;

internal sealed class MarkdownView : StackPanel
{
    private const int IndentWidth = 8;
    private const int MaxIndent = 8;

    private readonly List<MarkdownBlock> _shown;
    private readonly List<MarkdownBlock> _parsed;

    public MarkdownView()
    {
        _shown = [];
        _parsed = [];
        Spacing = 8;
    }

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

        if (block.Kind == MarkdownBlockKind.Rule)
        {
            return CreateRule(block.Text);
        }

        var text = new ChatText { TextWrapping = TextWrapping.Wrap };
        text.Classes.Add(block.Kind == MarkdownBlockKind.Heading ? "heading" : "paragraph");
        AddInlines(text, block.Text, 0, false);
        return block.Kind == MarkdownBlockKind.ListItem ? CreateItem(block, text) : text;
    }

    private static Grid CreateItem(MarkdownBlock block, ChatText text)
    {
        var marker = new TextBlock { Text = block.Marker, MinWidth = 18, Margin = new Thickness(0, 0, 6, 0) };
        marker.Classes.Add("marker");
        Grid.SetColumn(text, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(Math.Min(block.Indent, MaxIndent) * IndentWidth, 0, 0, 0), Children = { marker, text } };
    }

    private static Grid CreateRule(string label)
    {
        var line = new Border { VerticalAlignment = VerticalAlignment.Center };
        line.Classes.Add("divider");
        Grid.SetColumn(line, 1);
        var rule = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0, 4), Children = { line } };

        if (label.Length > 0)
        {
            var text = new TextBlock { Text = label, Margin = new Thickness(0, 0, 12, 0) };
            text.Classes.Add("secondary");
            rule.Children.Add(text);
        }

        return rule;
    }

    private static int AddInlines(ChatText target, string text, int position, bool isBold)
    {
        var rest = text.AsSpan();

        while (!rest.IsEmpty)
        {
            var start = rest.IndexOfAny('`', '*', '[');

            if (start < 0)
            {
                break;
            }

            if (rest[start] == '[' && TryReadLink(rest[start..], out var label, out var address, out var read))
            {
                position = AddRun(target, rest[..start], position, isBold);
                var run = CreateRun(label, isBold);

                if (Uri.TryCreate(address, UriKind.Absolute, out var link) && (link.Scheme == Uri.UriSchemeHttps || link.Scheme == Uri.UriSchemeHttp))
                {
                    run.Classes.Add("link");
                    target.AddLink(position, label.Length, link);
                }

                target.Inlines!.Add(run);
                position += label.Length;
                rest = rest[(start + read)..];
                continue;
            }

            var marker = rest[start..].StartsWith("**") ? "**" : rest[start] == '`' ? "`" : null;
            var length = marker is null ? -1 : rest[(start + marker.Length)..].IndexOf(marker);

            if (marker is null || length <= 0)
            {
                var skipped = start + (marker?.Length ?? 1);
                position = AddRun(target, rest[..skipped], position, isBold);
                rest = rest[skipped..];
                continue;
            }

            position = AddRun(target, rest[..start], position, isBold);
            var content = rest.Slice(start + marker.Length, length).ToString();

            if (marker == "`")
            {
                var code = CreateRun(content, isBold);
                code.FontFamily = CodeView.CodeFont;
                code.Classes.Add("code");
                target.Inlines!.Add(code);
                position += content.Length;
            }
            else
            {
                position = AddInlines(target, content, position, true);
            }

            rest = rest[(start + length + (2 * marker.Length))..];
        }

        return AddRun(target, rest, position, isBold);
    }

    private static int AddRun(ChatText target, ReadOnlySpan<char> text, int position, bool isBold)
    {
        if (!text.IsEmpty)
        {
            target.Inlines!.Add(CreateRun(text.ToString(), isBold));
        }

        return position + text.Length;
    }

    private static Run CreateRun(string text, bool isBold)
    {
        var run = new Run(text);

        if (isBold)
        {
            run.FontWeight = FontWeight.Medium;
        }

        return run;
    }

    private static bool TryReadLink(ReadOnlySpan<char> text, out string label, out string address, out int length)
    {
        label = address = string.Empty;
        length = 0;
        var middle = text.IndexOf("](");
        var end = middle < 0 ? -1 : text[middle..].IndexOf(')');

        if (middle <= 1 || end <= 2 || text[..middle].Contains('\n'))
        {
            return false;
        }

        label = text[1..middle].ToString().Replace("`", string.Empty).Replace("**", string.Empty);
        address = text[(middle + 2)..(middle + end)].ToString();
        length = middle + end + 1;
        return label.Length > 0 && !address.Contains(' ');
    }
}
