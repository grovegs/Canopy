namespace GroveGames.Canopy.App.Chats;

internal readonly struct ChatLink
{
    private readonly int _start;
    private readonly int _length;
    private readonly Uri _address;

    public Uri Address => _address;

    public ChatLink(int start, int length, Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);

        _start = start;
        _length = length;
        _address = address;
    }

    public bool Contains(int position)
    {
        return position >= _start && position < _start + _length;
    }
}
