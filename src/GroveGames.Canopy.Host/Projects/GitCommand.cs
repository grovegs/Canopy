using System.ComponentModel;
using System.Diagnostics;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Projects;

internal static class GitCommand
{
    public static Task<string?> RunAsync(string directory, string[] arguments, CancellationToken cancellationToken)
    {
        return RunAsync(directory, arguments, [], cancellationToken);
    }

    public static async Task<string?> RunAsync(string directory, string[] arguments, KeyValuePair<string, string>[] environment, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(environment);

        var startInfo = new ProcessStartInfo("git", ["-C", directory, .. arguments]);
        startInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
        startInfo.Environment["GCM_INTERACTIVE"] = "never";

        foreach (var (name, value) in environment)
        {
            startInfo.Environment[name] = value;
        }

        try
        {
            var result = await CommandRunner.RunAsync(startInfo, cancellationToken).ConfigureAwait(false);
            return result.ExitCode == 0 ? result.Output.TrimEnd('\n') : null;
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    public static async Task<bool> CanRunAsync(string program, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(program);

        try
        {
            return (await CommandRunner.RunAsync(new ProcessStartInfo(program, ["--version"]), cancellationToken).ConfigureAwait(false)).ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    public static async Task<string[]?> ListAsync(string directory, string[] arguments, KeyValuePair<string, string>[] environment, CancellationToken cancellationToken)
    {
        return (await RunAsync(directory, arguments, environment, cancellationToken).ConfigureAwait(false))?.Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }
}
