using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GroveGames.Canopy.Host.Processes;

internal static partial class CommandLines
{
    private const uint QueryLimitedInformation = 0x1000;
    private const int CommandLineInformation = 60;
    private const int MaxLength = 128 * 1024;

    public static async Task<string[]> ReadAsync(string programName)
    {
        ArgumentException.ThrowIfNullOrEmpty(programName);

        if (OperatingSystem.IsWindows())
        {
            return ReadOnWindows(programName);
        }

        var result = await CommandRunner.RunAsync(new ProcessStartInfo("/bin/ps", ["-axww", "-o", "pid=,args="]), CancellationToken.None).ConfigureAwait(false);
        return result.Output.Split('\n');
    }

    [SupportedOSPlatform("windows")]
    private static string[] ReadOnWindows(string programName)
    {
        var lines = new List<string>();

        foreach (var process in Process.GetProcessesByName(programName))
        {
            using (process)
            {
                if (ReadCommandLine(process.Id) is { } line)
                {
                    lines.Add(string.Create(CultureInfo.InvariantCulture, $"{process.Id} {line}"));
                }
            }
        }

        return [.. lines];
    }

    [SupportedOSPlatform("windows")]
    private static unsafe string? ReadCommandLine(int id)
    {
        var handle = OpenProcess(QueryLimitedInformation, 0, (uint)id);

        if (handle == 0)
        {
            return null;
        }

        try
        {
            var buffer = new byte[MaxLength];

            fixed (byte* start = buffer)
            {
                if (NtQueryInformationProcess(handle, CommandLineInformation, start, (uint)buffer.Length, out _) != 0)
                {
                    return null;
                }

                var length = *(ushort*)start / sizeof(char);
                return new string(*(char**)(start + sizeof(nint)), 0, length);
            }
        }
        finally
        {
            _ = CloseHandle(handle);
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(uint access, int isInherited, uint id);

    [LibraryImport("kernel32.dll")]
    private static partial int CloseHandle(nint handle);

    [LibraryImport("ntdll.dll")]
    private static unsafe partial int NtQueryInformationProcess(nint process, int kind, byte* buffer, uint length, out uint needed);
}
