using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.Versioning;

namespace GroveGames.Canopy.Host.Processes;

[SupportedOSPlatform("linux")]
internal static class LinuxPrograms
{
    public static ImmutableArray<int> FindProcesses(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var found = ImmutableArray.CreateBuilder<int>();

        foreach (var directory in Directory.EnumerateDirectories("/proc"))
        {
            if (int.TryParse(Path.GetFileName(directory), CultureInfo.InvariantCulture, out var processId) && Holds(directory, path))
            {
                found.Add(processId);
            }
        }

        return found.ToImmutable();
    }

    private static bool Holds(string directory, string path)
    {
        try
        {
            foreach (var file in Directory.EnumerateFileSystemEntries(Path.Combine(directory, "fd")))
            {
                if (new FileInfo(file).LinkTarget == path)
                {
                    return true;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        return false;
    }
}
