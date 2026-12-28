using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Agents.Claude;

internal static class ClaudeSessions
{
    private static readonly TimeSpan s_startTolerance = TimeSpan.FromMinutes(1);

    public static ImmutableArray<int> Find(string directory, string sessionId)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        if (!Directory.Exists(directory))
        {
            return [];
        }

        var found = ImmutableArray.CreateBuilder<int>();

        foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(path));
                var root = document.RootElement;

                if (AgentJson.GetString(root, "sessionId"u8) == sessionId
                    && AgentJson.Get(root, "pid"u8) is { ValueKind: JsonValueKind.Number } pid && pid.TryGetInt32(out var processId)
                    && AgentJson.Get(root, "startedAt"u8) is { ValueKind: JsonValueKind.Number } started && started.TryGetInt64(out var startedAt)
                    && IsRunning(processId, DateTimeOffset.FromUnixTimeMilliseconds(startedAt)))
                {
                    found.Add(processId);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or ArgumentOutOfRangeException)
            {
            }
        }

        return found.ToImmutable();
    }

    public static string GetVersion(string directory, string sessionId)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        return Directory.Exists(directory) && Path.GetFileName(sessionId) == sessionId
            ? FileVersions.Read([.. Directory.EnumerateDirectories(directory).Select(project => Path.Combine(project, sessionId + ".jsonl"))])
            : string.Empty;
    }

    private static bool IsRunning(int processId, DateTimeOffset startedAt)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return (startedAt - process.StartTime).Duration() < s_startTolerance;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
