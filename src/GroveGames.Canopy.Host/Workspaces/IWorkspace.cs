using System.Collections.Immutable;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Workspaces;

// One tab: a project with its agent, its engine and its running game, here or on another computer.
// It belongs to the thread that made it, which is the UI thread, and raises its events there.
public interface IWorkspace
{
    WorkspaceInfo Info { get; }
    WorkspaceState State { get; }
    IReadOnlyList<ChatMessage> Messages { get; }

    event Action? StateChanged;

    // Carries the index of the first message that is new, longer or gone.
    event Action<int>? MessagesChanged;

    // The picture for one viewer, or null when the engine has none that can be sent.
    IGameStream? OpenGame();

    // The empty size leaves it to the window or the engine.
    void Resize(GameSize size);

    // Signs in and opens the engine. Does nothing the second time.
    void Start();

    // Returns false when the agent is busy or not signed in, and the message was not sent.
    Task<bool> AskAsync(string text);
    void Interrupt();
    void Run(int actionId);
    void Answer(string permissionId, AgentPermissionAnswer answer);

    // An empty name goes back to the first message.
    void Rename(string name);
    void StartNew();
    void OpenSaved(string chatId);
    Task<ImmutableArray<SavedChat>> GetSavedAsync();

    // The image of the game's own icon, or null.
    Task<byte[]?> ReadIconAsync();
}
