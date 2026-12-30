using System.Collections.Concurrent;
using System.Collections.Immutable;
using GroveGames.Canopy.Host.Engines.Unity;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Html;

public sealed class HtmlEngine : IEngine
{
    private const string Restart = "restart";
    private const string WrapperNote = "- The page is wrapped in a Unity project for the stores. The game is only the page, and Canopy keeps Unity closed. Use Unity only when the person asks for something in the app around the page.";
    private static readonly string[] s_icons = ["icon.png", "favicon.png", "apple-touch-icon.png", "icon-512.png", "icon-192.png"];
    private static readonly ImmutableArray<EngineCommand> s_commands = [new(Restart, "Start the game again"), new("errors", "Show what is wrong with the game")];

    private readonly string _dataDirectory;
    private readonly TimeProvider _timeProvider;
    private readonly string? _program;
    private readonly BrowserCopies _copies;
    private readonly ConcurrentDictionary<string, HtmlPage> _pages;

    public string Name => "HTML game";
    public ImmutableArray<EngineCommand> Commands => s_commands;
    public string Icon => "M1,3 L15,3 L15,13 L1,13 Z M1,6 L15,6 M6,8 L4,9.5 L6,11 M10,8 L12,9.5 L10,11";

    public HtmlEngine(string dataDirectory, TimeProvider timeProvider)
        : this(dataDirectory, timeProvider, null)
    {
    }

    internal HtmlEngine(string dataDirectory, TimeProvider timeProvider, string? program)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _dataDirectory = dataDirectory;
        _timeProvider = timeProvider;
        _program = program;
        _copies = new BrowserCopies(Path.Combine(dataDirectory, "browsers"), timeProvider);
        _pages = new ConcurrentDictionary<string, HtmlPage>();
    }

    public bool Supports(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return HtmlFiles.FindPage(directory) is not null;
    }

    public string GetInstructions(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        using var reader = new StreamReader(typeof(HtmlEngine).Assembly.GetManifestResourceStream("GroveGames.Canopy.Host.Engines.Html.instructions.md")!);
        var instructions = reader.ReadToEnd()
            .Replace("PAGE", HtmlFiles.FindPage(directory), StringComparison.Ordinal)
            .Replace("LOG", new Project(directory, _dataDirectory).EngineLogPath, StringComparison.Ordinal);
        return File.Exists(Path.Combine(directory, "index.html")) ? instructions : instructions + WrapperNote;
    }

    public string? FindGameIcon(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        if (HtmlFiles.FindPage(directory) is not { } page)
        {
            return null;
        }

        var folder = Path.GetDirectoryName(page)!;
        return s_icons.Select(name => Path.Combine(folder, name)).FirstOrDefault(File.Exists) ?? UnityIcon.FindAround(directory);
    }

    public IGameStream? GetStream(string directory)
    {
        return GetPage(directory);
    }

    public Task ResizeAsync(string directory, GameSize size, CancellationToken cancellationToken)
    {
        GetPage(directory).SetSize(size);
        return Task.CompletedTask;
    }

    public Task<EngineResult> OpenAsync(string directory, string answer, CancellationToken cancellationToken)
    {
        return GetPage(directory).OpenAsync(cancellationToken);
    }

    public Task<string> RunAsync(string directory, string command, CancellationToken cancellationToken)
    {
        if (command == Restart)
        {
            GetPage(directory).Reload();
            return Task.FromResult("The game starts again.");
        }

        var errors = GameLog.ReadErrors(new Project(directory, _dataDirectory).EngineLogPath);
        return Task.FromResult(errors.Length > 0 ? $"The game has errors:\n{errors}" : "The game has no errors.");
    }

    public Task<EngineResult> WaitAsync(string directory, EngineStatus known, CancellationToken cancellationToken)
    {
        return GetPage(directory).WaitAsync(known, cancellationToken);
    }

    public Task AnswerAsync(string directory, string answer, CancellationToken cancellationToken)
    {
        GetPage(directory).Answer(answer);
        return Task.CompletedTask;
    }

    public async Task<EngineResult> CloseAsync(string directory, string answer, CancellationToken cancellationToken)
    {
        await GetPage(directory).CloseAsync().ConfigureAwait(false);
        return EngineResult.Closed();
    }

    private HtmlPage GetPage(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        var project = new Project(directory, _dataDirectory);
        return _pages.GetOrAdd(project.Key, _ => new HtmlPage(HtmlFiles.FindPage(directory) ?? Path.Combine(directory, "index.html"), project, _timeProvider, _copies, _program));
    }
}
