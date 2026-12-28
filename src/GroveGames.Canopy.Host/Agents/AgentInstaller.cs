using System.ComponentModel;
using System.Diagnostics;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Agents;

// Runs the maker's own installer, the same command the user could paste into a terminal.
internal static class AgentInstaller
{
    public static async Task<AgentInstallResult> RunAsync(string command, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(command);

        var path = await LoginShell.GetPathAsync(cancellationToken).ConfigureAwait(false);

        if (command.StartsWith("npm", StringComparison.Ordinal) && LoginShell.Find("npm", path) is null)
        {
            return AgentInstallResult.NeedsNode;
        }

        try
        {
            var startInfo = CreateStartInfo(command);
            startInfo.Environment["PATH"] = path;
            var result = await CommandRunner.RunAsync(startInfo, string.Empty, cancellationToken).ConfigureAwait(false);
            return result.ExitCode == 0 ? AgentInstallResult.Installed : AgentInstallResult.Failed;
        }
        catch (Exception exception) when (exception is Win32Exception or IOException)
        {
            return AgentInstallResult.Failed;
        }
    }

    // Without pipefail a download that failed looks like a success, because the shell behind it had nothing to do.
    private static ProcessStartInfo CreateStartInfo(string command)
    {
        return OperatingSystem.IsWindows()
            ? new ProcessStartInfo("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", $"$ErrorActionPreference = 'Stop'; {command}; exit $LASTEXITCODE"]) { CreateNoWindow = true }
            : new ProcessStartInfo("/bin/bash", ["-c", $"set -o pipefail; {command}"]);
    }
}
