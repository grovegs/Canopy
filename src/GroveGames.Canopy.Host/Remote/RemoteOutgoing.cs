namespace GroveGames.Canopy.Host.Remote;

internal readonly struct RemoteOutgoing
{
    private readonly byte[]? _command;
    private readonly RemoteInput _input;

    public byte[]? Command => _command;
    public RemoteInput Input => _input;

    public RemoteOutgoing(byte[] command)
    {
        ArgumentNullException.ThrowIfNull(command);

        _command = command;
        _input = default;
    }

    public RemoteOutgoing(RemoteInput input)
    {
        _command = null;
        _input = input;
    }
}
