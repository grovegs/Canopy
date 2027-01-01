using System.Text;

namespace GroveGames.Canopy.App.Chats;

internal static class MarkdownParser
{
    private const string Fence = "```";
    private const string LineCharacters = "─━═—";
    private const int MinDrawnLine = 5;

    public static void Parse(string text, List<MarkdownBlock> output)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(output);

        var pending = new StringBuilder();
        var pendingKind = MarkdownBlockKind.Paragraph;
        var marker = string.Empty;
        var indent = 0;
        var isFenced = false;

        foreach (var rawLine in text.AsSpan().EnumerateLines())
        {
            var line = rawLine.TrimEnd();
            var content = line.TrimStart();

            if (content.StartsWith(Fence))
            {
                Flush(pending, pendingKind, marker, indent, output);
                isFenced = !isFenced;
                pendingKind = isFenced ? MarkdownBlockKind.Code : MarkdownBlockKind.Paragraph;
            }
            else if (isFenced)
            {
                Append(pending, line);
            }
            else if (content.IsEmpty)
            {
                Flush(pending, pendingKind, marker, indent, output);
                pendingKind = MarkdownBlockKind.Paragraph;
            }
            else if (TryReadHeading(content, out var heading))
            {
                Flush(pending, pendingKind, marker, indent, output);
                pendingKind = MarkdownBlockKind.Paragraph;
                output.Add(new MarkdownBlock(MarkdownBlockKind.Heading, heading.ToString()));
            }
            else if (TryReadRule(content, out var label))
            {
                Flush(pending, pendingKind, marker, indent, output);
                pendingKind = MarkdownBlockKind.Paragraph;
                output.Add(new MarkdownBlock(MarkdownBlockKind.Rule, label.ToString()));
            }
            else if (TryReadListItem(content, out var itemMarker, out var item))
            {
                Flush(pending, pendingKind, marker, indent, output);
                pendingKind = MarkdownBlockKind.ListItem;
                marker = itemMarker;
                indent = line.Length - content.Length;
                pending.Append(item);
            }
            else if (content[0] == '|')
            {
                if (pendingKind != MarkdownBlockKind.Code)
                {
                    Flush(pending, pendingKind, marker, indent, output);
                    pendingKind = MarkdownBlockKind.Code;
                }

                Append(pending, content);
            }
            else
            {
                if (pendingKind == MarkdownBlockKind.Code)
                {
                    Flush(pending, pendingKind, marker, indent, output);
                    pendingKind = MarkdownBlockKind.Paragraph;
                }

                Append(pending, content);
            }
        }

        Flush(pending, pendingKind, marker, indent, output);
    }

    private static void Append(StringBuilder pending, ReadOnlySpan<char> line)
    {
        if (pending.Length > 0)
        {
            pending.Append('\n');
        }

        pending.Append(line);
    }

    private static void Flush(StringBuilder pending, MarkdownBlockKind kind, string marker, int indent, List<MarkdownBlock> output)
    {
        if (pending.Length == 0)
        {
            return;
        }

        var isItem = kind == MarkdownBlockKind.ListItem;
        output.Add(new MarkdownBlock(kind, pending.ToString(), isItem ? marker : string.Empty, isItem ? indent : 0));
        pending.Clear();
    }

    private static bool TryReadHeading(ReadOnlySpan<char> content, out ReadOnlySpan<char> heading)
    {
        var level = content.IndexOfAnyExcept('#');
        heading = level is > 0 and <= 6 && content[level] == ' ' ? content[(level + 1)..] : default;
        return !heading.IsEmpty;
    }

    private static bool TryReadRule(ReadOnlySpan<char> content, out ReadOnlySpan<char> label)
    {
        label = default;

        if (content.Length >= 3 && content[0] is '-' or '*' or '_' && content.IndexOfAnyExcept(content[0]) < 0)
        {
            return true;
        }

        var drawn = content.Trim('`');

        if (drawn.Length - drawn.TrimEnd(LineCharacters).Length < MinDrawnLine)
        {
            return false;
        }

        label = drawn.Trim(LineCharacters).Trim();
        return true;
    }

    private static bool TryReadListItem(ReadOnlySpan<char> content, out string marker, out ReadOnlySpan<char> item)
    {
        if (content.Length > 2 && content[0] is '-' or '*' or '+' && content[1] == ' ')
        {
            marker = "•";
            item = content[2..].TrimStart();
            return true;
        }

        var digits = content.IndexOfAnyExceptInRange('0', '9');

        if (digits is > 0 and < 4 && content[digits..].StartsWith(". "))
        {
            marker = content[..(digits + 1)].ToString();
            item = content[(digits + 2)..].TrimStart();
            return true;
        }

        marker = string.Empty;
        item = default;
        return false;
    }
}
