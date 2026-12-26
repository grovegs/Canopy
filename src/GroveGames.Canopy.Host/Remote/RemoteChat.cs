using System.Collections.Immutable;
using System.Text.Json.Serialization;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Host.Remote;

// The messages from an index on. The first one continues what the device already has of it, so a long reply is not sent again and again.
internal sealed class RemoteChat
{
    private readonly ulong _tab;
    private readonly int _first;
    private readonly int _known;
    private readonly ImmutableArray<ChatMessage> _messages;

    public ulong Tab => _tab;
    public int First => _first;
    public int Known => _known;
    public ImmutableArray<ChatMessage> Messages => _messages;

    [JsonConstructor]
    public RemoteChat(ulong tab, int first, int known, ImmutableArray<ChatMessage> messages)
    {
        _tab = tab;
        _first = first;
        _known = known;
        _messages = messages.IsDefault ? [] : messages;
    }
}
