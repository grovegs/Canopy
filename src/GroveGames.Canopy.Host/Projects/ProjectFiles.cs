using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Projects;

// Finds files of a project by a part of their name, so the user can mention them.
internal sealed class ProjectFiles
{
    private const int MaxFiles = 100_000;
    private const int MaxFound = 8;
    private static readonly TimeSpan s_maxAge = TimeSpan.FromSeconds(10);

    private readonly string _directory;
    private readonly TimeProvider _timeProvider;
    private Task<string[]>? _files;
    private long _readAt;

    public ProjectFiles(string directory, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _directory = directory;
        _timeProvider = timeProvider;
    }

    // Paths inside the project, the best ones first.
    public async Task<ImmutableArray<string>> FindAsync(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);

        // One list serves everything that is typed in a row.
        if (_files is null || _files.IsFaulted || _files.IsCanceled || _timeProvider.GetElapsedTime(_readAt) > s_maxAge)
        {
            _readAt = _timeProvider.GetTimestamp();
            _files = Task.Run(() => ReadAsync(cancellationToken), cancellationToken);
        }

        var files = await _files.ConfigureAwait(false);
        return await Task.Run(() => Find(files, text), cancellationToken).ConfigureAwait(false);
    }

    private static ImmutableArray<string> Find(string[] files, string text)
    {
        return
        [
            .. files
                .Select(file => (File: file, Rank: Rank(file, text)))
                .Where(static found => found.Rank >= 0)
                .OrderBy(static found => found.Rank)
                .ThenBy(static found => found.File.Length)
                .ThenBy(static found => found.File, StringComparer.Ordinal)
                .Take(MaxFound)
                .Select(static found => found.File),
        ];
    }

    private static int Rank(string file, string text)
    {
        var name = Path.GetFileName(file.AsSpan());

        if (name.StartsWith(text, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        if (name.Contains(text, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        return file.Contains(text, StringComparison.OrdinalIgnoreCase) ? 2 : -1;
    }

    // Git knows which files are the user's and which ones a tool made.
    private async Task<string[]> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            string[] arguments = ["-C", _directory, "ls-files", "-z", "--cached", "--others", "--exclude-standard"];
            var result = await CommandRunner.RunAsync(new ProcessStartInfo("git", arguments), cancellationToken).ConfigureAwait(false);

            if (result.ExitCode == 0)
            {
                return [.. result.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Distinct().Take(MaxFiles)];
            }
        }
        catch (Win32Exception)
        {
            // Without git, the folder itself has to do.
        }

        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        return
        [
            .. Directory.EnumerateFiles(_directory, "*", options)
                .Take(MaxFiles)
                .Select(file => Path.GetRelativePath(_directory, file).Replace('\\', '/'))
                .Where(static file => !file.StartsWith('.') && !file.Contains("/.", StringComparison.Ordinal)),
        ];
    }
}
