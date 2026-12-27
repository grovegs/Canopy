using System.Collections.Immutable;
using System.Text.Json.Serialization;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Workspaces;

// Everything a tab shows, except the conversation and the picture of the game.
public sealed class WorkspaceState
{
    private readonly string _title;
    private readonly string _branch;
    private readonly bool _isStarted;
    private readonly bool _isWorking;
    private readonly bool _isAsking;
    private readonly bool _isGameRunning;
    private readonly bool _hasSaved;
    private readonly bool _canChooseAgent;
    private readonly string _activity;
    private readonly string _agentName;
    private readonly string _agentIcon;
    private readonly GameSize _size;
    private readonly WorkspaceNotice? _agent;
    private readonly WorkspaceNotice _engine;
    private readonly WorkspacePermission? _permission;
    private readonly WaitingMessage? _waiting;
    private readonly ImmutableArray<AgentOption> _options;

    public string Title => _title;
    public string Branch => _branch;
    public bool IsStarted => _isStarted;
    public bool IsWorking => _isWorking;

    // The engine asks something, which covers the game until it is answered.
    public bool IsAsking => _isAsking;
    public bool IsGameRunning => _isGameRunning;
    public bool HasSaved => _hasSaved;

    // A new conversation can belong to another agent.
    public bool CanChooseAgent => _canChooseAgent;
    public string Activity => _activity;

    // Both are empty until the user has chosen an agent for the conversation.
    public string AgentName => _agentName;
    public string AgentIcon => _agentIcon;

    // Empty when the game follows the window.
    public GameSize Size => _size;

    // Stands in the place of the chat until an agent is chosen and the user is signed in.
    public WorkspaceNotice? Agent => _agent;
    public WorkspaceNotice Engine => _engine;
    public WorkspacePermission? Permission => _permission;
    public WaitingMessage? Waiting => _waiting;

    // What the user can choose about the agent.
    public ImmutableArray<AgentOption> Options => _options;

    [JsonIgnore]
    public bool NeedsAnswer => _isAsking || _permission is not null;

    [JsonConstructor]
    public WorkspaceState(string title, string branch, bool isStarted, bool isWorking, bool isAsking, bool isGameRunning, bool hasSaved, bool canChooseAgent, string activity, string agentName, string agentIcon, GameSize size, WorkspaceNotice? agent, WorkspaceNotice engine, WorkspacePermission? permission, WaitingMessage? waiting, ImmutableArray<AgentOption> options)
    {
        _title = title ?? string.Empty;
        _branch = branch ?? string.Empty;
        _isStarted = isStarted;
        _isWorking = isWorking;
        _isAsking = isAsking;
        _isGameRunning = isGameRunning;
        _hasSaved = hasSaved;
        _canChooseAgent = canChooseAgent;
        _activity = activity ?? string.Empty;
        _agentName = agentName ?? string.Empty;
        _agentIcon = agentIcon ?? string.Empty;
        _size = size;
        _agent = agent;
        _engine = engine ?? new WorkspaceNotice(string.Empty, string.Empty, []);
        _permission = permission;
        _waiting = waiting;
        _options = options.IsDefault ? [] : options;
    }
}
