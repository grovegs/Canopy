using System.Collections.Immutable;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Workspaces;

public interface IWorkspace
{
    WorkspaceInfo Info { get; }
    WorkspaceState State { get; }
    IReadOnlyList<ChatMessage> Messages { get; }

    event Action? StateChanged;

    event Action<int>? MessagesChanged;

    IGameStream? OpenGame();

    void Resize(GameSize size);

    void Start();

    Task<bool> AskAsync(string text, ImmutableArray<string> files = default, int place = 0);

    Task<string?> AddFileAsync(string path, CancellationToken cancellationToken);
    Task<ImmutableArray<AgentCommand>> GetCommandsAsync();

    Task<ImmutableArray<string>> FindFilesAsync(string text);

    Task<bool> TakeBackAsync(int id);

    void Choose(string optionId, string value);
    void Interrupt();

    void SendNow();
    void Run(int actionId);
    void Answer(string permissionId, AgentPermissionAnswer answer);

    void Rename(string name);
    void StartNew();
    void OpenSaved(string chatId);
    Task<ImmutableArray<SavedChat>> GetSavedAsync();

    Task<byte[]?> ReadIconAsync();
}
