using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace GroveGames.Canopy.Host.Projects;

public sealed partial class Project
{
    private const int KeyBytes = 8;

    private readonly string _directory;
    private readonly string _name;
    private readonly string _key;
    private readonly string _dataDirectory;

    public static string DefaultDataDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".canopy");

    public string Directory => _directory;
    public string Name => _name;
    public string Key => _key;
    public string SocketPath => Path.Combine(_dataDirectory, "game.sock");
    public string PortPath => Path.Combine(_dataDirectory, "game.port");
    public string ChatPath => Path.Combine(_dataDirectory, "chat.jsonl");
    public string ConsoleLogPath => Path.Combine(_dataDirectory, "console.log");
    public string EngineLogPath => Path.Combine(_dataDirectory, "engine.log");
    public string PagePath => Path.Combine(_dataDirectory, "page");
    public string OldPagePath => Path.Combine(_dataDirectory, "browser", "Default");
    public string RunnerPath => Path.Combine(_dataDirectory, "runner");
    public string GodotPath => Path.Combine(_dataDirectory, "godot");
    public string FilesPath => Path.Combine(_dataDirectory, "files");
    public string RecoveredPath => Path.Combine(_dataDirectory, "recovered");
    public string SurfaceService => "com.grovegames.canopy.surfaces." + _key;

    public string DataDirectory => _dataDirectory;
    public string AgentSettingsPath => Path.Combine(_dataDirectory, "agents");

    public Project(string directory, string dataDirectory, string? name = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);

        _directory = Resolve(directory);
        _name = name ?? GetName(_directory, Resolve(Path.Combine(dataDirectory, GitWorktrees.FolderName)));
        _key = CreateKey(_directory);
        _dataDirectory = Path.Combine(dataDirectory, "projects", _key);
    }

    public string GetAgentSettingsPath(string agentId)
    {
        ArgumentException.ThrowIfNullOrEmpty(agentId);

        return Path.Combine(AgentSettingsPath, agentId + ".json");
    }

    internal static string CreateKey(string resolvedDirectory)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(resolvedDirectory));
        return Convert.ToHexStringLower(hash.AsSpan(0, KeyBytes));
    }

    internal static string Resolve(string directory)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));

        if (OperatingSystem.IsWindows())
        {
            var folder = new DirectoryInfo(path);
            return folder.Exists ? folder.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? path : path;
        }

        var resolved = realpath(path, 0);

        if (resolved == 0)
        {
            return path;
        }

        var result = Marshal.PtrToStringUTF8(resolved)!;
        free(resolved);
        return result;
    }

    private static string GetName(string directory, string worktrees)
    {
        var relative = Path.GetRelativePath(worktrees, directory);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)
            ? Path.GetFileName(directory)
            : relative.Split(Path.DirectorySeparatorChar)[0];
    }

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint realpath(string path, nint buffer);

    [LibraryImport("libc")]
    private static partial void free(nint pointer);
}
