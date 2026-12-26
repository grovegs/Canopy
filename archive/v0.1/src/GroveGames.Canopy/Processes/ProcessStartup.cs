using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;

namespace GroveGames.Canopy.Processes;

/// <summary>Builds <see cref="Process"/> instances the same way for both runners.</summary>
internal static class ProcessStartup
{
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static Process Create(
        string fileName,
        ImmutableArray<string> arguments,
        string? workingDirectory,
        ImmutableDictionary<string, string?>? environment,
        bool redirectStandardInput)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);

        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = redirectStandardInput,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = s_utf8,
            StandardErrorEncoding = s_utf8,
        };

        if (redirectStandardInput)
        {
            startInfo.StandardInputEncoding = s_utf8;
        }

        if (!arguments.IsDefault)
        {
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }
        }

        if (workingDirectory is not null)
        {
            startInfo.WorkingDirectory = workingDirectory;
        }

        if (environment is not null)
        {
            foreach (var (name, value) in environment)
            {
                if (value is null)
                {
                    startInfo.Environment.Remove(name);
                }
                else
                {
                    startInfo.Environment[name] = value;
                }
            }
        }

        return new Process { StartInfo = startInfo };
    }

    public static void KillTree(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already exited, or never associated with a process.
        }
    }
}
