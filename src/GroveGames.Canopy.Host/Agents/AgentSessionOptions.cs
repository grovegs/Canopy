using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Agents;

public readonly struct AgentSessionOptions
{
    private readonly string _workingDirectory;
    private readonly string _instructions;
    private readonly string? _sessionId;
    private readonly ImmutableArray<AgentSetting> _settings;

    public string WorkingDirectory => _workingDirectory;
    public string Instructions => _instructions;
    public string? SessionId => _sessionId;
    public ImmutableArray<AgentSetting> Settings => _settings;

    // A session id continues that conversation.
    public AgentSessionOptions(string workingDirectory, string instructions, string? sessionId, ImmutableArray<AgentSetting> settings)
    {
        ArgumentException.ThrowIfNullOrEmpty(workingDirectory);
        ArgumentNullException.ThrowIfNull(instructions);

        _workingDirectory = workingDirectory;
        _instructions = instructions;
        _sessionId = sessionId;
        _settings = settings;
    }
}
