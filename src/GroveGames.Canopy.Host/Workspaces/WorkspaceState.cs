using System.Text.Json.Serialization;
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
    private readonly string _activity;
    private readonly GameSize _size;
    private readonly GameSize _picture;
    private readonly WorkspaceNotice? _agent;
    private readonly WorkspaceNotice _engine;
    private readonly WorkspacePermission? _permission;

    public string Title => _title;
    public string Branch => _branch;
    public bool IsStarted => _isStarted;
    public bool IsWorking => _isWorking;

    // The engine asks something, which covers the game until it is answered.
    public bool IsAsking => _isAsking;
    public bool IsGameRunning => _isGameRunning;
    public bool HasSaved => _hasSaved;
    public string Activity => _activity;

    // Empty when the user chose none.
    public GameSize Size => _size;

    // What the game is drawn with. Empty when it follows the window, or is not known yet.
    public GameSize Picture => _picture;

    // Stands in the place of the chat until the user is signed in.
    public WorkspaceNotice? Agent => _agent;
    public WorkspaceNotice Engine => _engine;
    public WorkspacePermission? Permission => _permission;

    [JsonIgnore]
    public bool NeedsAnswer => _isAsking || _permission is not null;

    [JsonConstructor]
    public WorkspaceState(string title, string branch, bool isStarted, bool isWorking, bool isAsking, bool isGameRunning, bool hasSaved, string activity, GameSize size, GameSize picture, WorkspaceNotice? agent, WorkspaceNotice engine, WorkspacePermission? permission)
    {
        _title = title ?? string.Empty;
        _branch = branch ?? string.Empty;
        _isStarted = isStarted;
        _isWorking = isWorking;
        _isAsking = isAsking;
        _isGameRunning = isGameRunning;
        _hasSaved = hasSaved;
        _activity = activity ?? string.Empty;
        _size = size;
        _picture = picture;
        _agent = agent;
        _engine = engine ?? new WorkspaceNotice(string.Empty, string.Empty, []);
        _permission = permission;
    }
}
