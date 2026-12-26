using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

// What the user wrote while the agent was working. It goes out when the agent is done.
public sealed class WaitingMessage
{
    private readonly string _text;
    private readonly ImmutableArray<string> _files;

    public string Text => _text;
    public ImmutableArray<string> Files => _files;

    [JsonConstructor]
    public WaitingMessage(string text, ImmutableArray<string> files)
    {
        _text = text ?? string.Empty;
        _files = files.IsDefault ? [] : files;
    }

    public WaitingMessage Add(string text, ImmutableArray<string> files)
    {
        var separator = _text.Length > 0 && text.Length > 0 ? "\n\n" : string.Empty;
        return new WaitingMessage(_text + separator + text, _files.AddRange(files));
    }

    // What the user sees of the files is their names.
    public string Describe()
    {
        if (_files.IsEmpty)
        {
            return _text;
        }

        var names = "Files: " + string.Join(", ", _files.Select(static file => Path.GetFileName(Path.TrimEndingDirectorySeparator(file))));
        return string.IsNullOrWhiteSpace(_text) ? names : $"{_text}\n\n{names}";
    }
}
