namespace GroveGames.Canopy.Host.Projects;

public readonly struct ChatEntry
{
    private readonly ChatEntryKind _kind;
    private readonly string _text;

    public ChatEntryKind Kind => _kind;
    public string Text => _text ?? string.Empty;

    public ChatEntry(ChatEntryKind kind, string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        _kind = kind;
        _text = text;
    }
}
