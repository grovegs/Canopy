using System.Collections.Immutable;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Engines;

public interface IEngine
{
    string Name { get; }

    string Icon { get; }
    ImmutableArray<EngineCommand> Commands { get; }
    bool Supports(string directory);
    string GetInstructions(string directory);

    string GetIgnoreTemplate(string directory);

    string? FindGameIcon(string directory);

    IGameStream? GetStream(string directory);

    Task ResizeAsync(string directory, GameSize size, CancellationToken cancellationToken);

    Task<EngineResult> OpenAsync(string directory, string answer, CancellationToken cancellationToken);

    Task<string> RunAsync(string directory, string command, CancellationToken cancellationToken);

    Task<EngineResult> WaitAsync(string directory, EngineStatus known, CancellationToken cancellationToken);

    Task AnswerAsync(string directory, string answer, CancellationToken cancellationToken);
    Task<EngineResult> CloseAsync(string directory, string answer, CancellationToken cancellationToken);
}
