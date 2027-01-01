using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GroveGames.Canopy.Host.Processes;

[SupportedOSPlatform("windows")]
internal static unsafe partial class WindowsPrograms
{
    private const string RestartManager = "rstrtmgr.dll";
    private const string Kernel = "kernel32.dll";
    private const int KeyLength = 33;
    private const int MoreData = 234;
    private const uint ProcessSnapshot = 2;

    public static ImmutableArray<int> FindProcesses(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var key = stackalloc char[KeyLength];

        if (RmStartSession(out var session, 0, key) != 0)
        {
            return [];
        }

        try
        {
            fixed (char* file = path)
            {
                if (RmRegisterResources(session, 1, &file, 0, 0, 0, 0) != 0)
                {
                    return [];
                }
            }

            var count = 0u;
            var result = RmGetList(session, out var needed, ref count, null, out _);

            if (result != MoreData || needed == 0)
            {
                return [];
            }

            var programs = new RestartManagerProcess[needed];
            count = needed;

            fixed (RestartManagerProcess* first = programs)
            {
                result = RmGetList(session, out _, ref count, first, out _);
            }

            return result == 0 ? [.. programs.AsSpan(0, (int)count).ToArray().Select(static program => program.ProcessId)] : [];
        }
        finally
        {
            _ = RmEndSession(session);
        }
    }

    public static HoldingProgram? Find(int processId, int ownId, string agentName)
    {
        return HoldingProgram.Choose(ReadChain(processId), ownId, agentName, GetAppName);
    }

    public static void Close(int processId, bool isApp)
    {
        using var process = Process.GetProcessById(processId);

        if (isApp)
        {
            process.CloseMainWindow();
            return;
        }

        process.Kill();
    }

    private static ImmutableArray<(int Id, string Name)> ReadChain(int processId)
    {
        var parents = ReadParents();
        var chain = ImmutableArray.CreateBuilder<(int Id, string Name)>();
        var latestStart = DateTime.MaxValue;

        while (parents.Remove(processId, out var parentId))
        {
            try
            {
                using var process = Process.GetProcessById(processId);

                if (process.StartTime > latestStart)
                {
                    break;
                }

                latestStart = process.StartTime;
                chain.Add((processId, process.ProcessName));
                processId = parentId;
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or Win32Exception)
            {
                break;
            }
        }

        return chain.ToImmutable();
    }

    private static Dictionary<int, int> ReadParents()
    {
        var parents = new Dictionary<int, int>();
        var snapshot = CreateToolhelp32Snapshot(ProcessSnapshot, 0);

        if (snapshot == -1)
        {
            return parents;
        }

        var entry = new SnapshotProcess { Size = (uint)sizeof(SnapshotProcess) };

        for (var hasMore = Process32FirstW(snapshot, &entry); hasMore != 0; hasMore = Process32NextW(snapshot, &entry))
        {
            parents[(int)entry.ProcessId] = (int)entry.ParentId;
        }

        _ = CloseHandle(snapshot);
        return parents;
    }

    private static string? GetAppName(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);

            if (process.MainWindowHandle == 0)
            {
                return null;
            }

            var product = process.MainModule?.FileVersionInfo.ProductName;
            return string.IsNullOrWhiteSpace(product) ? process.ProcessName : product;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or Win32Exception or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [LibraryImport(RestartManager)]
    private static partial int RmStartSession(out uint session, int flags, char* key);

    [LibraryImport(RestartManager)]
    private static partial int RmRegisterResources(uint session, uint fileCount, char** files, uint processCount, nint processes, uint serviceCount, nint services);

    [LibraryImport(RestartManager)]
    private static partial int RmGetList(uint session, out uint needed, ref uint count, RestartManagerProcess* processes, out uint reasons);

    [LibraryImport(RestartManager)]
    private static partial int RmEndSession(uint session);

    [LibraryImport(Kernel)]
    private static partial nint CreateToolhelp32Snapshot(uint flags, uint processId);

    [LibraryImport(Kernel)]
    private static partial int Process32FirstW(nint snapshot, SnapshotProcess* entry);

    [LibraryImport(Kernel)]
    private static partial int Process32NextW(nint snapshot, SnapshotProcess* entry);

    [LibraryImport(Kernel)]
    private static partial int CloseHandle(nint handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct RestartManagerProcess
    {
        public int ProcessId;
        public uint StartTimeLow;
        public uint StartTimeHigh;
        public fixed char AppName[256];
        public fixed char ServiceName[64];
        public int Kind;
        public uint Status;
        public uint SessionId;
        public int CanRestart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SnapshotProcess
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public nint HeapId;
        public uint ModuleId;
        public uint ThreadCount;
        public uint ParentId;
        public int Priority;
        public uint Flags;
        public fixed char FileName[260];
    }
}
