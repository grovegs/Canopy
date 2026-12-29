namespace GroveGames.Canopy.App.Chats;

internal readonly struct MarkdownBlock : IEquatable<MarkdownBlock>
{
    private readonly MarkdownBlockKind _kind;
    private readonly string _text;
    private readonly string _marker;
    private readonly int _indent;

    public MarkdownBlockKind Kind => _kind;
    public string Text => _text;
    public string Marker => _marker;
    public int Indent => _indent;

    public MarkdownBlock(MarkdownBlockKind kind, string text, string marker = "", int indent = 0)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(marker);

        _kind = kind;
        _text = text;
        _marker = marker;
        _indent = indent;
    }

    public bool Equals(MarkdownBlock other)
    {
        return _kind == other._kind && _text == other._text && _marker == other._marker && _indent == other._indent;
    }

    public override bool Equals(object? obj)
    {
        return obj is MarkdownBlock other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(_kind, _text, _marker, _indent);
    }
}
