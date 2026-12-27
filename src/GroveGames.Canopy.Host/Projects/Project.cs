using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace GroveGames.Canopy.Host.Projects;

// A folder the user works in, and where Canopy keeps what belongs to it.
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
    public string ChatPath => Path.Combine(_dataDirectory, "chat.jsonl");
    // What the game writes. The log of the engine itself may have more in it, such as the access token of Unity.
    public string ConsoleLogPath => Path.Combine(_dataDirectory, "console.log");
    public string EngineLogPath => Path.Combine(_dataDirectory, "engine.log");
    public string BrowserPath => Path.Combine(_dataDirectory, "browser");
    public string GodotPath => Path.Combine(_dataDirectory, "godot");
    public string FilesPath => Path.Combine(_dataDirectory, "files");
    public string RecoveredPath => Path.Combine(_dataDirectory, "recovered");
    public string SurfaceService => "com.grovegames.canopy.surfaces." + _key;

    public Project(string directory, string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);

        _directory = Resolve(directory);
        _name = GetName(_directory, Resolve(Path.Combine(dataDirectory, GitWorktrees.FolderName)));
        _key = CreateKey(_directory);
        _dataDirectory = Path.Combine(dataDirectory, "projects", _key);
    }

    public string GetAgentSettingsPath(string agentId)
    {
        ArgumentException.ThrowIfNullOrEmpty(agentId);

        return Path.Combine(_dataDirectory, "agents", agentId + ".json");
    }

    // An engine package computes the same key from its own project folder to find the right socket.
    internal static string CreateKey(string resolvedDirectory)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(resolvedDirectory));
        return Convert.ToHexStringLower(hash.AsSpan(0, KeyBytes));
    }

    // One folder has one key, whatever links or letter case led to it.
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

    // A project inside a worktree goes by the name of the worktree, which tells it from the original.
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
