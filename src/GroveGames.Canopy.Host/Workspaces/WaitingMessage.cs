using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

public sealed class WaitingMessage
{
    private const string FilesLabel = "Files: ";

    private readonly int _id;
    private readonly string _text;
    private readonly ImmutableArray<string> _files;

    public int Id => _id;
    public string Text => _text;
    public ImmutableArray<string> Files => _files;

    [JsonConstructor]
    public WaitingMessage(int id, string text, ImmutableArray<string> files)
    {
        _id = id;
        _text = text ?? string.Empty;
        _files = files.IsDefault ? [] : files;
    }

    public static WaitingMessage? Join(ImmutableArray<WaitingMessage> messages)
    {
        return messages.IsDefaultOrEmpty ? null : new WaitingMessage(0, string.Join("\n\n", messages.Select(static message => message.Text).Where(static text => text.Length > 0)), [.. messages.SelectMany(static message => message.Files)]);
    }

    public static string RemoveFiles(string description)
    {
        ArgumentNullException.ThrowIfNull(description);

        var start = description.LastIndexOf("\n\n", StringComparison.Ordinal) is >= 0 and var end ? end + 2 : 0;
        return description.AsSpan(start).StartsWith(FilesLabel, StringComparison.Ordinal) ? description[..Math.Max(0, start - 2)] : description;
    }

    public string Describe()
    {
        if (_files.IsEmpty)
        {
            return _text;
        }

        var names = FilesLabel + string.Join(", ", _files.Select(static file => Path.GetFileName(Path.TrimEndingDirectorySeparator(file))));
        return string.IsNullOrWhiteSpace(_text) ? names : $"{_text}\n\n{names}";
    }
}
