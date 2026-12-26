using System.Text.Json;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Sessions;

/// <summary>
/// Stores session state as JSON (by default <c>~/.canopy/state.json</c>), keyed by the full
/// project path. Writes go to a temporary file first and replace the old one.
/// </summary>
public sealed class FileSessionStateStore : ISessionStateStore
{
    private readonly string _filePath;
    private readonly SemaphoreSlim _lock;

    /// <summary>Creates a store that reads and writes <paramref name="filePath"/>.</summary>
    public FileSessionStateStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = filePath;
        _lock = new SemaphoreSlim(1, 1);
    }

    /// <summary><c>~/.canopy/state.json</c>.</summary>
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".canopy", "state.json");

    /// <inheritdoc />
    public async ValueTask<string?> GetAgentSessionIdAsync(string projectPath, CancellationToken cancellationToken)
    {
        var key = NormalizeKey(projectPath);
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var state = await ReadAsync(cancellationToken).ConfigureAwait(false);
            return state.Projects.TryGetValue(key, out var project) ? project.AgentSessionId : null;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask SetAgentSessionIdAsync(string projectPath, string sessionId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        var key = NormalizeKey(projectPath);
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var state = await ReadAsync(cancellationToken).ConfigureAwait(false);
            if (!state.Projects.TryGetValue(key, out var project))
            {
                project = new ProjectState();
                state.Projects[key] = project;
            }

            project.AgentSessionId = sessionId;
            await WriteAsync(state, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    private static string NormalizeKey(string projectPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectPath));
    }

    private async ValueTask<SessionState> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return new SessionState();
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            var state = await JsonSerializer
                .DeserializeAsync(stream, SessionStateJsonContext.Default.SessionState, cancellationToken)
                .ConfigureAwait(false);
            return state ?? new SessionState();
        }
        catch (JsonException)
        {
            // A corrupt file loses only the resume id; the next write replaces it.
            return new SessionState();
        }
    }

    private async ValueTask WriteAsync(SessionState state, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = _filePath + ".tmp";
        await using (var stream = File.Create(temporaryPath))
        {
            await JsonSerializer
                .SerializeAsync(stream, state, SessionStateJsonContext.Default.SessionState, cancellationToken)
                .ConfigureAwait(false);
        }

        File.Move(temporaryPath, _filePath, overwrite: true);
    }
}

/// <summary>Contents of the state file.</summary>
internal sealed class SessionState
{
    public SessionState()
    {
        Projects = new Dictionary<string, ProjectState>(StringComparer.Ordinal);
    }

    public Dictionary<string, ProjectState> Projects { get; set; }
}

/// <summary>State kept for one project.</summary>
internal sealed class ProjectState
{
    public string? AgentSessionId { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(SessionState))]
internal sealed partial class SessionStateJsonContext : JsonSerializerContext;
