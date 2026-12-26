using System.Diagnostics;

namespace GroveGames.Canopy.Host.Processes;

public static class LoginShell
{
    private const string Marker = "__canopy__";
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);

    // An app opened from Finder gets a bare PATH, so tools installed with Homebrew or npm are only visible to the user's shell.
    public static async Task<string> GetPathAsync(CancellationToken cancellationToken)
    {
        var fallback = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var shell = Environment.GetEnvironmentVariable("SHELL");

        if (string.IsNullOrEmpty(shell))
        {
            return fallback;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_timeout);

        try
        {
            var result = await CommandRunner.RunAsync(new ProcessStartInfo(shell, ["-ilc", $"/usr/bin/printf '{Marker}%s{Marker}' \"$(/usr/bin/printenv PATH)\""]), timeout.Token).ConfigureAwait(false);
            return ReadPath(result.Output) ?? fallback;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return fallback;
        }
    }

    public static string? Find(string fileName, string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(path);

        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory, fileName);

            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    internal static string? ReadPath(string output)
    {
        var start = output.IndexOf(Marker, StringComparison.Ordinal);

        if (start < 0)
        {
            return null;
        }

        start += Marker.Length;
        var end = output.IndexOf(Marker, start, StringComparison.Ordinal);
        return end > start ? output[start..end] : null;
    }
}
