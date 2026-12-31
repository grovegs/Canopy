namespace GroveGames.Canopy.Host.Projects;

internal static class ProjectSearch
{
    private const int MaxDepth = 4;
    private const int MaxFolders = 5000;
    private const int MaxFound = 100;
    private const string PackagesFolder = "node_modules";

    private static readonly EnumerationOptions s_options = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };

    public static async Task<string[]> FindAsync(string directory, Func<string, bool> isProject, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(isProject);

        var found = await Task.Run(() => Search(directory, isProject, cancellationToken), cancellationToken).ConfigureAwait(false);

        if (found.Length < 2)
        {
            return found;
        }

        string[] places = [.. found.Select(folder => Path.GetRelativePath(directory, folder).Replace('\\', '/'))];
        var ignored = (await GitCommand.RunAsync(directory, ["-c", "core.quotePath=false", "check-ignore", "--", .. places], cancellationToken).ConfigureAwait(false))?.Split('\n') ?? [];
        string[] kept = [.. found.Where((_, index) => !ignored.Contains(places[index]))];
        return kept.Length > 0 ? kept : found;
    }

    private static string[] Search(string directory, Func<string, bool> isProject, CancellationToken cancellationToken)
    {
        var found = new List<string>();
        var waiting = new Queue<(string Folder, int Depth)>();
        waiting.Enqueue((directory, 0));

        for (var seen = 0; seen < MaxFolders && found.Count < MaxFound && waiting.TryDequeue(out var next); seen++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (isProject(next.Folder))
            {
                found.Add(next.Folder);
                continue;
            }

            if (next.Depth == MaxDepth)
            {
                continue;
            }

            foreach (var folder in ListFolders(next.Folder))
            {
                waiting.Enqueue((folder, next.Depth + 1));
            }
        }

        return [.. found];
    }

    private static IEnumerable<string> ListFolders(string folder)
    {
        try
        {
            return Directory.GetDirectories(folder, "*", s_options).Where(static path => Path.GetFileName(path) is var name && !name.StartsWith('.') && name != PackagesFolder).Order(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
