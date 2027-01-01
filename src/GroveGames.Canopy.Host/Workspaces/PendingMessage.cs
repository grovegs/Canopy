namespace GroveGames.Canopy.Host.Workspaces;

internal sealed class PendingMessage
{
    private readonly WaitingMessage _message;
    private readonly string _key;
    private bool _isGiven;

    public WaitingMessage Message => _message;
    public string Key => _key;
    public bool IsGiven => _isGiven;
    public bool IsCommand => _message.Text.StartsWith('/');

    public PendingMessage(WaitingMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        _message = message;
        _key = Guid.NewGuid().ToString();
    }

    public void SetGiven(bool isGiven)
    {
        _isGiven = isGiven;
    }
}
