using System.Diagnostics;

namespace GroveGames.Canopy.Host.Processes;

public static class LoginShell
{
    private const string Marker = "__canopy__";
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);
    private static readonly Lock s_lock = new();

    private static readonly string[] s_extensions = OperatingSystem.IsWindows() ? [".exe", ".cmd"] : [string.Empty];

    private static Task<string>? s_path;

    public static Task<string> GetPathAsync(CancellationToken cancellationToken)
    {
        lock (s_lock)
        {
            if (s_path is null or { IsCompleted: true })
            {
                s_path = ReadPathAsync();
            }

            return s_path.WaitAsync(cancellationToken);
        }
    }

    public static string? Find(string fileName, string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(path);

        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var extension in s_extensions)
            {
                var candidate = Path.Combine(directory, fileName + extension);

                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    public static string AddUserFolder(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".local", "bin") + Path.PathSeparator + path;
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

    private static async Task<string> ReadPathAsync()
    {
        var fallback = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var shell = Environment.GetEnvironmentVariable("SHELL");

        if (OperatingSystem.IsWindows())
        {
            return fallback + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User);
        }

        if (string.IsNullOrEmpty(shell))
        {
            return fallback;
        }

        using var timeout = new CancellationTokenSource(s_timeout);

        try
        {
            var result = await CommandRunner.RunAsync(new ProcessStartInfo(shell, ["-ilc", $"/usr/bin/printf '{Marker}%s{Marker}' \"$(/usr/bin/printenv PATH)\""]), timeout.Token).ConfigureAwait(false);
            return ReadPath(result.Output) ?? fallback;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or OperationCanceledException)
        {
            return fallback;
        }
    }
}
