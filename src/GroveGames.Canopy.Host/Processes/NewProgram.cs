using System.ComponentModel;
using System.Diagnostics;

namespace GroveGames.Canopy.Host.Processes;

public static class NewProgram
{
    private const int StillWritten = 26;

    private static readonly TimeSpan s_retryTime = TimeSpan.FromMilliseconds(20);

    public static async Task WaitUntilItStartsAsync(string program, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(program);
        ArgumentNullException.ThrowIfNull(timeProvider);

        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        while (!await TryStartAsync(program, cancellationToken).ConfigureAwait(false))
        {
            await Task.Delay(s_retryTime, timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<bool> TryStartAsync(string program, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(program, ["--version"]);
        startInfo.Environment["ELECTRON_RUN_AS_NODE"] = "1";

        try
        {
            await CommandRunner.RunAsync(startInfo, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Win32Exception exception)
        {
            return exception.NativeErrorCode != StillWritten;
        }
    }
}
