using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Remote;

// Something the user did on another device. What the text and the number mean depends on the kind.
internal sealed class RemoteCommand
{
    private readonly RemoteCommandKind _kind;
    private readonly ulong _tab;
    private readonly int _request;
    private readonly string _text;
    private readonly int _number;
    private readonly ImmutableArray<string> _files;

    public RemoteCommandKind Kind => _kind;
    public ulong Tab => _tab;

    // The reply carries it too. 0 wants none.
    public int Request => _request;
    public string Text => _text;
    public int Number => _number;
    public ImmutableArray<string> Files => _files;

    [JsonConstructor]
    public RemoteCommand(RemoteCommandKind kind, ulong tab, int request, string text, int number, ImmutableArray<string> files)
    {
        _kind = kind;
        _tab = tab;
        _request = request;
        _text = text ?? string.Empty;
        _number = number;
        _files = files.IsDefault ? [] : files;
    }
}
