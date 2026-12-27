using System.Collections.Immutable;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Engines;

// Opens a project's engine out of sight and closes it again. In between the agent works with it, or the user with a command.
public interface IEngine
{
    string Name { get; }

    // Path data of a line drawing, for a game without an icon of its own.
    string Icon { get; }
    ImmutableArray<EngineCommand> Commands { get; }
    bool Supports(string directory);
    string GetInstructions(string directory);

    // The image file with the icon the user gave the game, or null. May look through the whole project.
    string? FindGameIcon(string directory);

    // The game as Canopy gets it from the engine itself, or null when the game connects to Canopy instead.
    IGameStream? GetStream(string directory);

    // Gives the game this size. The empty one leaves it to the engine. Does nothing when the engine is not open.
    Task ResizeAsync(string directory, GameSize size, CancellationToken cancellationToken);

    // The answer is the value of the choice the user made, or empty when nothing was asked yet.
    Task<EngineResult> OpenAsync(string directory, string answer, CancellationToken cancellationToken);

    // Runs one of the commands in an open engine and says how it went, in one line or with the errors of the game below it.
    Task<string> RunAsync(string directory, string command, CancellationToken cancellationToken);

    // Completes when an engine that Canopy opened is no longer in the known status: it is gone, asks something, or stopped asking.
    Task<EngineResult> WaitAsync(string directory, EngineStatus known, CancellationToken cancellationToken);

    // Answers a question from WaitAsync.
    Task AnswerAsync(string directory, string answer, CancellationToken cancellationToken);
    Task<EngineResult> CloseAsync(string directory, string answer, CancellationToken cancellationToken);
}
