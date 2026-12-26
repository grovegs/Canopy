namespace GroveGames.Canopy.Desktop.Chats;

internal readonly struct MarkdownBlock : IEquatable<MarkdownBlock>
{
    private readonly MarkdownBlockKind _kind;
    private readonly string _text;

    public MarkdownBlockKind Kind => _kind;
    public string Text => _text;

    public MarkdownBlock(MarkdownBlockKind kind, string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        _kind = kind;
        _text = text;
    }

    public bool Equals(MarkdownBlock other)
    {
        return _kind == other._kind && _text == other._text;
    }

    public override bool Equals(object? obj)
    {
        return obj is MarkdownBlock other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(_kind, _text);
    }
}
