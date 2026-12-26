namespace GroveGames.Canopy.Host.Agents;

public readonly struct AgentSessionOptions
{
    private readonly string _workingDirectory;
    private readonly string _instructions;
    private readonly string? _sessionId;

    public string WorkingDirectory => _workingDirectory;
    public string Instructions => _instructions;
    public string? SessionId => _sessionId;

    // A session id continues that conversation.
    public AgentSessionOptions(string workingDirectory, string instructions, string? sessionId)
    {
        ArgumentException.ThrowIfNullOrEmpty(workingDirectory);
        ArgumentNullException.ThrowIfNull(instructions);

        _workingDirectory = workingDirectory;
        _instructions = instructions;
        _sessionId = sessionId;
    }
}
