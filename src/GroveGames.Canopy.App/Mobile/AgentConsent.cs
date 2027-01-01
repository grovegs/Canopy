namespace GroveGames.Canopy.App.Mobile;

internal sealed class AgentConsent
{
    private readonly string _path;
    private readonly HashSet<string> _allowed;

    public IReadOnlyCollection<string> Allowed => _allowed;

    public AgentConsent(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);

        _path = Path.Combine(dataDirectory, "agents");
        _allowed = File.Exists(_path) ? [.. File.ReadAllLines(_path)] : [];
    }

    public bool IsGiven(string agentName)
    {
        ArgumentNullException.ThrowIfNull(agentName);

        return agentName.Length == 0 || _allowed.Contains(agentName);
    }

    public void Give(string agentName)
    {
        ArgumentException.ThrowIfNullOrEmpty(agentName);

        if (_allowed.Add(agentName))
        {
            File.WriteAllLines(_path, _allowed);
        }
    }

    public void TakeBack(string agentName)
    {
        ArgumentException.ThrowIfNullOrEmpty(agentName);

        if (_allowed.Remove(agentName))
        {
            File.WriteAllLines(_path, _allowed);
        }
    }
}
