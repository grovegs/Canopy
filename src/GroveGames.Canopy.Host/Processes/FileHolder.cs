using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace GroveGames.Canopy.Host.Processes;

internal sealed class FileHolder
{
    private const string Bundle = ".app/";
    private const string BundlePrograms = ".app/Contents/MacOS/";
    private static readonly TimeSpan s_closeTimeout = TimeSpan.FromSeconds(10);

    private readonly int _processId;
    private readonly int _programId;
    private readonly string _name;
    private readonly bool _isApp;

    public int ProcessId => _processId;
    public int ProgramId => _programId;
    public string Name => _name;
    public bool IsApp => _isApp;

    private FileHolder(int processId, int programId, string name, bool isApp)
    {
        _processId = processId;
        _programId = programId;
        _name = name;
        _isApp = isApp;
    }

    public static async Task<FileHolder?> FindAsync(string path, string programName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(programName);

        if (OperatingSystem.IsWindows() || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var holders = await CommandRunner.RunAsync(new ProcessStartInfo("lsof", ["-t", "--", path]), cancellationToken).ConfigureAwait(false);
            var processes = await CommandRunner.RunAsync(new ProcessStartInfo("ps", ["-axo", "pid=,ppid=,tty=,comm="]), cancellationToken).ConfigureAwait(false);

            foreach (var line in holders.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(line, CultureInfo.InvariantCulture, out var processId) && Read(processes.Output, processId, Environment.ProcessId, programName) is { } holder)
                {
                    return holder;
                }
            }
        }
        catch (Win32Exception)
        {
        }

        return null;
    }

    public static FileHolder? Read(string processes, int processId, int ownId, string programName)
    {
        ArgumentNullException.ThrowIfNull(processes);
        ArgumentException.ThrowIfNullOrEmpty(programName);

        var rows = new Dictionary<int, (int ParentId, string Terminal, string Path)>();

        foreach (var line in processes.Split('\n'))
        {
            var parts = line.Split(' ', 4, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (parts.Length == 4 && int.TryParse(parts[0], CultureInfo.InvariantCulture, out var id) && int.TryParse(parts[1], CultureInfo.InvariantCulture, out var parentId))
            {
                rows[id] = (parentId, parts[2], parts[3]);
            }
        }

        if (!rows.TryGetValue(processId, out var holder))
        {
            return null;
        }

        var appId = 0;
        var appPath = holder.Path;
        var current = processId;

        while (rows.Remove(current, out var row))
        {
            if (current == ownId)
            {
                return null;
            }

            if (row.Path.Contains(BundlePrograms, StringComparison.Ordinal))
            {
                appId = current;
                appPath = row.Path;
            }

            current = row.ParentId;
        }

        if (!holder.Terminal.StartsWith('?'))
        {
            return new FileHolder(processId, processId, $"{programName} in a terminal", false);
        }

        var name = GetAppName(appPath) ?? $"{programName} in the background";
        return appId == 0 ? new FileHolder(processId, processId, name, false) : new FileHolder(processId, appId, name, true);
    }

    public async Task<bool> CloseAsync(TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        try
        {
            using var process = Process.GetProcessById(_processId);

            if (!OperatingSystem.IsMacOS() || !_isApp || !MacPrograms.Quit(_programId))
            {
                await CommandRunner.RunAsync(new ProcessStartInfo("kill", [_programId.ToString(CultureInfo.InvariantCulture)]), cancellationToken).ConfigureAwait(false);
            }

            await process.WaitForExitAsync(cancellationToken).WaitAsync(s_closeTimeout, timeProvider, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private static string? GetAppName(string path)
    {
        var end = path.IndexOf(Bundle, StringComparison.Ordinal);
        return end < 0 ? null : path[(path.LastIndexOf('/', end) + 1)..end];
    }
}
