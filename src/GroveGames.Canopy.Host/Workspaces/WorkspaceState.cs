using System.Collections.Immutable;
using System.Text.Json.Serialization;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Workspaces;

public sealed class WorkspaceState
{
    private readonly string _title;
    private readonly string _branch;
    private readonly string _repository;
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
    private readonly ImmutableArray<WaitingMessage> _queue;
    private readonly ImmutableArray<AgentMeter> _usage;

    public string Title => _title;
    public string Branch => _branch;
    public string Repository => _repository;
    public bool IsStarted => _isStarted;
    public bool IsWorking => _isWorking;

    public bool IsAsking => _isAsking;
    public bool IsGameRunning => _isGameRunning;
    public bool HasSaved => _hasSaved;

    public bool CanChooseAgent => _canChooseAgent;
    public string Activity => _activity;

    public string AgentName => _agentName;
    public string AgentIcon => _agentIcon;

    public GameSize Size => _size;

    public WorkspaceNotice? Agent => _agent;
    public WorkspaceNotice Engine => _engine;
    public WorkspacePermission? Permission => _permission;
    public WaitingMessage? Waiting => _waiting;

    public ImmutableArray<AgentOption> Options => _options;
    public ImmutableArray<WaitingMessage> Queue => _queue;
    public ImmutableArray<AgentMeter> Usage => _usage;

    [JsonIgnore]
    public bool NeedsAnswer => _isAsking || _permission is not null;

    [JsonConstructor]
    public WorkspaceState(string title, string branch, bool isStarted, bool isWorking, bool isAsking, bool isGameRunning, bool hasSaved, bool canChooseAgent, string activity, string agentName, string agentIcon, GameSize size, WorkspaceNotice? agent, WorkspaceNotice engine, WorkspacePermission? permission, WaitingMessage? waiting, ImmutableArray<AgentOption> options, ImmutableArray<WaitingMessage> queue = default, ImmutableArray<AgentMeter> usage = default, string repository = "")
    {
        _title = title ?? string.Empty;
        _branch = branch ?? string.Empty;
        _repository = repository ?? string.Empty;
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
        _queue = !queue.IsDefault ? queue : waiting is null ? [] : [waiting];
        _waiting = waiting ?? WaitingMessage.Join(queue);
        _options = options.IsDefault ? [] : options;
        _usage = usage.IsDefault ? [] : usage;
    }

    public WorkspaceState HideGame(WorkspaceNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);

        return new WorkspaceState(_title, _branch, _isStarted, _isWorking, _isAsking, false, _hasSaved, _canChooseAgent, _activity, _agentName, _agentIcon, _size, _agent, notice, _permission, _waiting, _options, _queue, _usage, _repository);
    }
}
