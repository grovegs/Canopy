using System.Collections.Frozen;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace GroveGames.Canopy.Host.Processes;

internal sealed class HoldingProgram
{
    private const string Bundle = ".app/";
    private const string BundlePrograms = ".app/Contents/MacOS/";
    private static readonly TimeSpan s_closeTimeout = TimeSpan.FromSeconds(10);
    private static readonly FrozenSet<string> s_shells = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "bash", "cmd", "nu", "powershell", "pwsh", "sh", "wsl", "zsh");
    private static readonly FrozenSet<string> s_desktop = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "explorer", "sihost", "svchost");

    private readonly int _processId;
    private readonly int _programId;
    private readonly string _name;
    private readonly bool _isApp;

    public int ProcessId => _processId;
    public int ProgramId => _programId;
    public string Name => _name;
    public bool IsApp => _isApp;

    public HoldingProgram(int processId, int programId, string name, bool isApp)
    {
        _processId = processId;
        _programId = programId;
        _name = name;
        _isApp = isApp;
    }

    public static async Task<HoldingProgram?> FindByFileAsync(string path, int ownId, string agentName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return await FindByProcessAsync(await FindProcessesAsync(path, cancellationToken).ConfigureAwait(false), ownId, agentName, cancellationToken).ConfigureAwait(false);
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    public static async Task<HoldingProgram?> FindByProcessAsync(ImmutableArray<int> processIds, int ownId, string agentName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(agentName);

        if (processIds.IsEmpty)
        {
            return null;
        }

        try
        {
            var processes = OperatingSystem.IsWindows() ? null : (await CommandRunner.RunAsync(new ProcessStartInfo("ps", ["-axo", "pid=,ppid=,tty=,comm="]), cancellationToken).ConfigureAwait(false)).Output;

            foreach (var processId in processIds)
            {
                var program = OperatingSystem.IsWindows() ? WindowsPrograms.Find(processId, ownId, agentName) : Read(processes!, processId, ownId, agentName);

                if (program is not null)
                {
                    return program;
                }
            }
        }
        catch (Win32Exception)
        {
        }

        return null;
    }

    public static HoldingProgram? Read(string processes, int processId, int ownId, string agentName)
    {
        ArgumentNullException.ThrowIfNull(processes);
        ArgumentException.ThrowIfNullOrEmpty(agentName);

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
            return new HoldingProgram(processId, processId, $"{agentName} in a terminal", false);
        }

        var name = GetAppName(appPath) ?? $"{agentName} in the background";
        return appId == 0 ? new HoldingProgram(processId, processId, name, false) : new HoldingProgram(processId, appId, name, true);
    }

    public static HoldingProgram? Choose(ImmutableArray<(int Id, string Name)> chain, int ownId, string agentName, Func<int, string?> getAppName)
    {
        ArgumentNullException.ThrowIfNull(getAppName);

        if (chain.IsEmpty || chain.Any(process => process.Id == ownId))
        {
            return null;
        }

        var processId = chain[0].Id;

        if (chain.Any(static process => s_shells.Contains(process.Name)))
        {
            return new HoldingProgram(processId, processId, $"{agentName} in a terminal", false);
        }

        for (var i = chain.Length - 1; i >= 0; i--)
        {
            if (!s_desktop.Contains(chain[i].Name) && getAppName(chain[i].Id) is { Length: > 0 } name)
            {
                return new HoldingProgram(processId, chain[i].Id, name, true);
            }
        }

        return new HoldingProgram(processId, processId, $"{agentName} in the background", false);
    }

    public async Task<bool> CloseAsync(TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        try
        {
            using var process = Process.GetProcessById(_processId);

            if (OperatingSystem.IsWindows())
            {
                WindowsPrograms.Close(_programId, _isApp);
            }
            else if (!OperatingSystem.IsMacOS() || !_isApp || !MacPrograms.Quit(_programId))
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

    private static async Task<ImmutableArray<int>> FindProcessesAsync(string path, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return await Task.Run(() => FindProcesses(path), cancellationToken).ConfigureAwait(false);
        }

        var result = await CommandRunner.RunAsync(new ProcessStartInfo("lsof", ["-t", "--", path]), cancellationToken).ConfigureAwait(false);
        return [.. result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => int.Parse(line, CultureInfo.InvariantCulture))];
    }

    private static ImmutableArray<int> FindProcesses(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsPrograms.FindProcesses(path);
        }

        return OperatingSystem.IsLinux() ? LinuxPrograms.FindProcesses(path) : [];
    }

    private static string? GetAppName(string path)
    {
        var end = path.IndexOf(Bundle, StringComparison.Ordinal);
        return end < 0 ? null : path[(path.LastIndexOf('/', end) + 1)..end];
    }
}
