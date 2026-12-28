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

    // With the empty size the game follows the window.
    void Resize(GameSize size);

    // Signs in and opens the engine. Does nothing the second time.
    void Start();

    // While the agent works, the message waits and goes out when it is done. Returns false when it cannot be taken.
    // The files are what AddFileAsync returned.
    Task<bool> AskAsync(string text, ImmutableArray<string> files = default);

    // Makes a file of this device one the agent can read, and returns its path there. Null when that failed.
    Task<string?> AddFileAsync(string path, CancellationToken cancellationToken);
    // What the agent does when a message starts with a slash.
    Task<ImmutableArray<AgentCommand>> GetCommandsAsync();

    // A few files of the project with this text in their path.
    Task<ImmutableArray<string>> FindFilesAsync(string text);

    // Takes the waiting message back. Returns false when it is already on its way.
    Task<bool> TakeBackAsync();

    // Chooses a value for one of the options of the agent. It counts from the next message on.
    void Choose(string optionId, string value);
    void Interrupt();

    // Stops the agent, so that the message that waits goes out.
    void SendNow();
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
