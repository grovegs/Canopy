using System.Diagnostics;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Agents.Claude;

namespace GroveGames.Canopy.Host.Tests.Agents.Claude;

public sealed class ClaudeSessionTests
{
    // Git brings one to Windows.
    private static readonly string s_shell = OperatingSystem.IsWindows() ? @"C:\Program Files\Git\bin\sh.exe" : "/bin/sh";
    // The first shell on a busy Windows machine takes more than ten seconds.
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    private static ClaudeSession Start(string script)
    {
        return new ClaudeSession(new ProcessStartInfo(s_shell, ["-c", script]));
    }

    private static async Task<AgentEvent> ReadUntilAsync(ClaudeSession session, AgentEventKind kind)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(s_timeout);

        while (true)
        {
            var agentEvent = await session.Events.ReadAsync(timeout.Token);

            if (agentEvent.Kind == kind)
            {
                return agentEvent;
            }
        }
    }

    [Fact]
    public async Task AnswerAsync_RecordedRequest_ReachesTheProcess()
    {
        var recording = Path.Combine(AppContext.BaseDirectory, "Agents", "Claude", "Recordings", "denied-write.jsonl");
        await using var session = Start($"grep can_use_tool '{recording}'; read answer; case \"$answer\" in *'\"behavior\":\"deny\"'*) echo '{{\"type\":\"result\",\"is_error\":true,\"result\":\"got deny\"}}';; esac; cat");
        var permission = await ReadUntilAsync(session, AgentEventKind.PermissionRequested);

        await session.AnswerAsync(permission.Id, AgentPermissionAnswer.Deny, TestContext.Current.CancellationToken);

        Assert.Equal("got deny", (await ReadUntilAsync(session, AgentEventKind.TurnCompleted)).Text);
    }

    [Fact]
    public async Task Events_ProcessFails_ReportsItsLastErrorAndCompletes()
    {
        await using var session = Start("echo 'first' >&2; echo 'it broke' >&2; exit 1");

        var stopped = await ReadUntilAsync(session, AgentEventKind.Stopped);

        Assert.Equal("it broke", stopped.Text);
        await session.Events.Completion.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DisposeAsync_ProcessThatIgnoresEndOfInput_IsStopped()
    {
        var session = Start("sleep 60");

        await session.DisposeAsync().AsTask().WaitAsync(s_timeout, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<ObjectDisposedException>(() => session.SendAsync("hi", [], TestContext.Current.CancellationToken));
    }
}
