using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

public readonly struct ChatMessage
{
    private readonly ChatMessageKind _kind;
    private readonly string _text;

    public ChatMessageKind Kind => _kind;
    public string Text => _text ?? string.Empty;

    [JsonConstructor]
    public ChatMessage(ChatMessageKind kind, string text)
    {
        _kind = kind;
        _text = text;
    }
}
