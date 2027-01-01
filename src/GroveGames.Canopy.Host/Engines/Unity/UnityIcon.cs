namespace GroveGames.Canopy.Host.Engines.Unity;

internal static class UnityIcon
{
    private const string GuidMark = "guid: ";
    private const int GuidLength = 32;
    private const string SettingsPath = "ProjectSettings/ProjectSettings.asset";

    private static readonly EnumerationOptions s_options = new() { RecurseSubdirectories = true, IgnoreInaccessible = true };

    public static string? Find(string directory)
    {
        try
        {
            var guids = ReadGuids(File.ReadLines(Path.Combine(directory, SettingsPath)));
            return guids.Count == 0 ? null : FindFile(Path.Combine(directory, "Assets"), guids);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string? FindAround(string directory)
    {
        for (var folder = Path.GetFullPath(directory); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (File.Exists(Path.Combine(folder, SettingsPath)))
            {
                return Find(folder);
            }

            if (Path.Exists(Path.Combine(folder, ".git")))
            {
                return null;
            }
        }

        return null;
    }

    internal static List<string> ReadGuids(IEnumerable<string> settings)
    {
        var guids = new List<string>();
        var isInside = false;

        foreach (var line in settings)
        {
            if (line.StartsWith("  m_", StringComparison.Ordinal))
            {
                if (isInside && !line.StartsWith("  m_BuildTargetPlatformIcons:", StringComparison.Ordinal))
                {
                    break;
                }

                isInside |= line.StartsWith("  m_BuildTargetIcons:", StringComparison.Ordinal);
            }

            if (isInside && ReadGuid(line) is { } guid && !guids.Contains(guid))
            {
                guids.Add(guid);
            }
        }

        return guids;
    }

    private static string? FindFile(string assets, List<string> guids)
    {
        var best = guids.Count;
        string? found = null;

        foreach (var meta in Directory.EnumerateFiles(assets, "*.meta", s_options))
        {
            var file = meta[..^".meta".Length];

            if (Path.GetExtension(file.AsSpan()) is not (".png" or ".PNG" or ".jpg" or ".JPG" or ".jpeg"))
            {
                continue;
            }

            var guid = File.ReadLines(meta).Select(ReadGuid).FirstOrDefault(guid => guid is not null);
            var rank = guid is null ? -1 : guids.IndexOf(guid);

            if (rank < 0 || rank >= best)
            {
                continue;
            }

            best = rank;
            found = file;

            if (rank == 0)
            {
                break;
            }
        }

        return found;
    }

    private static string? ReadGuid(string line)
    {
        var start = line.IndexOf(GuidMark, StringComparison.Ordinal) + GuidMark.Length;
        return start >= GuidMark.Length && line.Length >= start + GuidLength ? line.Substring(start, GuidLength) : null;
    }
}
