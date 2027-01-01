namespace GroveGames.Canopy.Host.Projects;

internal sealed class SideFiles
{
    private const long MaxSettings = 1024 * 1024;
    private const long MaxLoose = 50 * 1024 * 1024;
    private const string KeptFolder = ".kept";

    private readonly string _root;

    public SideFiles(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);

        _root = Path.Combine(root, KeptFolder);
    }

    public static Task<string[]?> ListAsync(string folder, CancellationToken cancellationToken)
    {
        return GitCommand.ListAsync(folder, ["ls-files", "--others", "--ignored", "--exclude-standard", "--directory", "-z"], [], cancellationToken);
    }

    public string? FindPlace(string projectKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectKey);

        var kept = Path.Combine(_root, projectKey);
        return Directory.Exists(kept) && Directory.EnumerateDirectories(kept).FirstOrDefault() is { } place ? Path.GetFileName(place) : null;
    }

    public void Keep(string projectKey, string place, string from, string[] paths)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectKey);
        ArgumentException.ThrowIfNullOrEmpty(place);
        ArgumentNullException.ThrowIfNull(paths);

        var kept = Path.Combine(_root, projectKey);

        if (Directory.Exists(kept))
        {
            return;
        }

        foreach (var path in paths.Where(static path => path.EndsWith('/')))
        {
            Move(Combine(from, path), Combine(Path.Combine(kept, place), path));
        }
    }

    public void Return(string projectKey, string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectKey);
        ArgumentException.ThrowIfNullOrEmpty(folder);

        var kept = Path.Combine(_root, projectKey);
        var place = Path.Combine(kept, Path.GetFileName(folder));

        if (!Directory.Exists(place))
        {
            return;
        }

        Merge(place, folder);
        Directory.Delete(kept, recursive: true);
    }

    public void Drop(IReadOnlySet<string> listed, string removed, string mark)
    {
        ArgumentNullException.ThrowIfNull(listed);
        ArgumentException.ThrowIfNullOrEmpty(removed);
        ArgumentNullException.ThrowIfNull(mark);

        if (!Directory.Exists(_root))
        {
            return;
        }

        foreach (var kept in Directory.GetDirectories(_root))
        {
            if (!listed.Contains(Path.GetFileName(kept)))
            {
                Move(kept, Path.Combine(removed, Guid.NewGuid().ToString("N") + mark));
            }
        }
    }

    public static void KeepLoose(string from, string to, string[] paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        foreach (var path in paths.Where(static path => !path.EndsWith('/')))
        {
            var file = new FileInfo(Combine(from, path));

            if (file.Exists && file.Length <= MaxLoose)
            {
                Move(file.FullName, Combine(to, path));
            }
        }
    }

    public static void ReturnLoose(string from, string folder)
    {
        if (!Directory.Exists(from))
        {
            return;
        }

        try
        {
            Merge(from, folder);
            Directory.Delete(from, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static void CopySettings(string from, string folder, string[] paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        foreach (var path in paths.Where(IsSetting))
        {
            var file = new FileInfo(Combine(from, path));
            var target = Combine(folder, path);

            if (file.Exists && file.LinkTarget is null && file.Length <= MaxSettings && !Path.Exists(target))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                file.CopyTo(target);
            }
        }
    }

    private static bool IsSetting(string path)
    {
        return !path.EndsWith('/') && Path.GetFileName(path) != ".DS_Store" && path.Split('/').Any(static part => part.StartsWith('.'));
    }

    private static void Merge(string from, string to)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(from))
        {
            var target = Path.Combine(to, Path.GetFileName(path));

            if (!Path.Exists(target))
            {
                Move(path, target);
            }
            else if (Directory.Exists(path) && Directory.Exists(target) && new DirectoryInfo(path).LinkTarget is null)
            {
                Merge(path, target);
            }
        }
    }

    private static void Move(string from, string to)
    {
        var isFolder = Directory.Exists(from);

        if (!isFolder && !File.Exists(from))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(to)!);

        if (isFolder)
        {
            Directory.Move(from, to);
        }
        else
        {
            File.Move(from, to);
        }
    }

    private static string Combine(string folder, string path)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(folder, path)));
    }
}
