using System.Collections.Concurrent;
using System.Collections.Immutable;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Godot;

// Runs a Godot project out of sight. Nothing is added to the project.
public sealed class GodotEngine : IEngine
{
    private const string Restart = "restart";
    private const string CSharpNote = "- Canopy also builds the C# code before it runs the game. When that fails, the game stops and the errors are in the same file.\n";
    private static readonly ImmutableArray<EngineCommand> s_commands = [new(Restart, "Start the game again"), new("errors", "Show what is wrong with the game")];

    private readonly string _dataDirectory;
    private readonly string? _editor;
    private readonly TimeProvider _timeProvider;
    private readonly ConcurrentDictionary<string, GodotGame> _games;

    public string Name => "Godot";
    public ImmutableArray<EngineCommand> Commands => s_commands;
    public string Icon => "M3,6 L3,3 L5,4 L6.5,2 L9.5,2 L11,4 L13,3 L13,6 L14.5,8 L14.5,11 Q8,16.5 1.5,11 L1.5,8 Z M5.5,8.5 L5.5,9.5 M10.5,8.5 L10.5,9.5 M8,9 L8,11";

    // Without an editor it looks for the installed one.
    public GodotEngine(string dataDirectory, string? editor, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _dataDirectory = dataDirectory;
        _editor = editor;
        _timeProvider = timeProvider;
        _games = new ConcurrentDictionary<string, GodotGame>();
    }

    public bool Supports(string directory)
    {
        return GodotProject.Exists(directory);
    }

    public string GetInstructions(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        using var reader = new StreamReader(typeof(GodotEngine).Assembly.GetManifestResourceStream("GroveGames.Canopy.Host.Engines.Godot.instructions.md")!);
        var instructions = reader.ReadToEnd().Replace("LOG", new Project(directory, _dataDirectory).EngineLogPath, StringComparison.Ordinal);
        return new GodotProject(directory).UsesCSharp ? instructions + CSharpNote : instructions;
    }

    public string? FindGameIcon(string directory)
    {
        return new GodotProject(directory).Icon;
    }

    public IGameStream? GetStream(string directory)
    {
        return GetGame(directory);
    }

    public Task ResizeAsync(string directory, GameSize size, CancellationToken cancellationToken)
    {
        GetGame(directory).SetSize(size);
        return Task.CompletedTask;
    }

    public Task<EngineResult> OpenAsync(string directory, string answer, CancellationToken cancellationToken)
    {
        return GetGame(directory).OpenAsync(cancellationToken);
    }

    public Task<string> RunAsync(string directory, string command, CancellationToken cancellationToken)
    {
        if (command == Restart)
        {
            GetGame(directory).Restart();
            return Task.FromResult("The game starts again.");
        }

        var errors = GameLog.ReadErrors(new Project(directory, _dataDirectory).EngineLogPath);
        return Task.FromResult(errors.Length > 0 ? $"The game has errors:\n{errors}" : "The game has no errors.");
    }

    public Task<EngineResult> WaitAsync(string directory, EngineStatus known, CancellationToken cancellationToken)
    {
        return GetGame(directory).WaitAsync(known, cancellationToken);
    }

    public Task AnswerAsync(string directory, string answer, CancellationToken cancellationToken)
    {
        GetGame(directory).RunAgain();
        return Task.CompletedTask;
    }

    // Only the game runs, so there is nothing unsaved.
    public async Task<EngineResult> CloseAsync(string directory, string answer, CancellationToken cancellationToken)
    {
        await GetGame(directory).CloseAsync().ConfigureAwait(false);
        return EngineResult.Closed();
    }

    private GodotGame GetGame(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        var project = new Project(directory, _dataDirectory);
        return _games.GetOrAdd(project.Key, _ => new GodotGame(project, _editor, _timeProvider));
    }
}
