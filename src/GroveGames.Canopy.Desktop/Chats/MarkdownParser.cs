using System.Text;

namespace GroveGames.Canopy.Desktop.Chats;

internal static class MarkdownParser
{
    private const string Fence = "```";

    public static void Parse(string text, List<MarkdownBlock> output)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(output);

        var pending = new StringBuilder();
        var pendingKind = MarkdownBlockKind.Paragraph;
        var isFenced = false;

        foreach (var rawLine in text.AsSpan().EnumerateLines())
        {
            var line = rawLine.TrimEnd();
            var content = line.TrimStart();

            if (content.StartsWith(Fence))
            {
                Flush(pending, pendingKind, output);
                isFenced = !isFenced;
                pendingKind = isFenced ? MarkdownBlockKind.Code : MarkdownBlockKind.Paragraph;
            }
            else if (isFenced)
            {
                Append(pending, line);
            }
            else if (content.IsEmpty)
            {
                Flush(pending, pendingKind, output);
                pendingKind = MarkdownBlockKind.Paragraph;
            }
            else if (TryReadHeading(content, out var heading))
            {
                Flush(pending, pendingKind, output);
                pendingKind = MarkdownBlockKind.Paragraph;
                output.Add(new MarkdownBlock(MarkdownBlockKind.Heading, heading.ToString()));
            }
            else if (TryReadListItem(line, content, out var item))
            {
                Flush(pending, pendingKind, output);
                pendingKind = MarkdownBlockKind.ListItem;
                pending.Append(item);
            }
            else if (content[0] == '|')
            {
                // Tables are shown as written, in a fixed-width font.
                if (pendingKind != MarkdownBlockKind.Code)
                {
                    Flush(pending, pendingKind, output);
                    pendingKind = MarkdownBlockKind.Code;
                }

                Append(pending, content);
            }
            else
            {
                if (pendingKind == MarkdownBlockKind.Code)
                {
                    Flush(pending, pendingKind, output);
                    pendingKind = MarkdownBlockKind.Paragraph;
                }

                Append(pending, content);
            }
        }

        Flush(pending, pendingKind, output);
    }

    private static void Append(StringBuilder pending, ReadOnlySpan<char> line)
    {
        if (pending.Length > 0)
        {
            pending.Append('\n');
        }

        pending.Append(line);
    }

    private static void Flush(StringBuilder pending, MarkdownBlockKind kind, List<MarkdownBlock> output)
    {
        if (pending.Length == 0)
        {
            return;
        }

        output.Add(new MarkdownBlock(kind, pending.ToString()));
        pending.Clear();
    }

    private static bool TryReadHeading(ReadOnlySpan<char> content, out ReadOnlySpan<char> heading)
    {
        var level = content.IndexOfAnyExcept('#');
        heading = level is > 0 and <= 6 && content[level] == ' ' ? content[(level + 1)..] : default;
        return !heading.IsEmpty;
    }

    private static bool TryReadListItem(ReadOnlySpan<char> line, ReadOnlySpan<char> content, out string item)
    {
        var indent = new string(' ', line.Length - content.Length);

        if (content.Length > 2 && content[0] is '-' or '*' or '+' && content[1] == ' ')
        {
            item = $"{indent}•  {content[2..]}";
            return true;
        }

        var digits = content.IndexOfAnyExceptInRange('0', '9');

        if (digits is > 0 and < 4 && content[digits..].StartsWith(". "))
        {
            item = $"{indent}{content}";
            return true;
        }

        item = string.Empty;
        return false;
    }
}
