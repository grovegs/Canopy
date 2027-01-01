using System.Diagnostics;
using GroveGames.Canopy.Host.Agents.Claude;

namespace GroveGames.Canopy.Host.Tests.Agents.Claude;

public sealed class ClaudeSessionsTests : IDisposable
{
    private readonly string _root;

    public ClaudeSessionsTests()
    {
        _root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    private void Write(string name, int processId, string sessionId, DateTimeOffset startedAt)
    {
        File.WriteAllText(Path.Combine(_root, name), $"{{\"pid\":{processId},\"sessionId\":\"{sessionId}\",\"startedAt\":{startedAt.ToUnixTimeMilliseconds()},\"kind\":\"interactive\",\"status\":\"idle\"}}");
    }

    [Fact]
    public void Find_SeveralFiles_ReturnsOnlyTheRunningProcessWithTheChat()
    {
        using var process = Process.GetCurrentProcess();
        DateTimeOffset started = process.StartTime;
        Write("1.json", process.Id, "wanted", started);
        Write("2.json", process.Id, "other", started);
        Write("3.json", process.Id, "wanted", started.AddDays(-1));
        Write("4.json", int.MaxValue, "wanted", started);
        File.WriteAllText(Path.Combine(_root, "5.json"), "{");

        Assert.Equal([process.Id], ClaudeSessions.Find(_root, "wanted"));
    }

    [Fact]
    public void GetVersion_ChatGrows_Changes()
    {
        var project = Directory.CreateDirectory(Path.Combine(_root, "-game")).FullName;
        var path = Path.Combine(project, "wanted.jsonl");
        File.WriteAllText(path, "{}");
        var before = ClaudeSessions.GetVersion(_root, "wanted");

        var same = ClaudeSessions.GetVersion(_root, "wanted");
        File.AppendAllText(path, "{}");

        Assert.NotEmpty(before);
        Assert.Equal(before, same);
        Assert.NotEqual(before, ClaudeSessions.GetVersion(_root, "wanted"));
        Assert.Empty(ClaudeSessions.GetVersion(_root, "other"));
    }

    [Fact]
    public void Find_MissingFolder_IsEmpty()
    {
        Assert.Empty(ClaudeSessions.Find(Path.Combine(_root, "none"), "wanted"));
    }
}
