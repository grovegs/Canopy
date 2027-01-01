using System.Diagnostics;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Agents.Claude;

namespace GroveGames.Canopy.Host.Tests.Agents.Claude;

public sealed class ClaudeSessionTests
{
    private static readonly string s_shell = OperatingSystem.IsWindows() ? @"C:\Program Files\Git\bin\sh.exe" : "/bin/sh";
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(60);

    private static ClaudeSession Start(string script)
    {
        return new ClaudeSession(new ProcessStartInfo(s_shell, ["-c", script]), new AgentUsage());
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
    public async Task TakeBackAsync_GivenMessage_SaysWhetherClaudeHadReadIt()
    {
        const string Script = """
            echo '{"type":"system","subtype":"init","session_id":"s","capabilities":["msg_lifecycle_v1"]}'
            read given; case "$given" in *'"uuid":"m1"'*) echo '{"type":"user","message":{"role":"user","content":"hi"},"uuid":"m1","isReplay":true}';; esac
            read first; echo '{"type":"control_response","response":{"subtype":"success","request_id":"m1","response":{"cancelled":false}}}'
            read second; echo '{"type":"control_response","response":{"subtype":"success","request_id":"m2","response":{"cancelled":true,"message_uuid":"m2"}}}'
            cat
            """;
        await using var session = Start(Script);
        await ReadUntilAsync(session, AgentEventKind.SessionStarted);

        Assert.True(await session.GiveAsync("m1", "hi", [], TestContext.Current.CancellationToken));
        Assert.Equal("m1", (await ReadUntilAsync(session, AgentEventKind.MessageTaken)).Id);
        Assert.False(await session.TakeBackAsync("m1", TestContext.Current.CancellationToken).WaitAsync(s_timeout, TestContext.Current.CancellationToken));
        Assert.True(await session.TakeBackAsync("m2", TestContext.Current.CancellationToken).WaitAsync(s_timeout, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SendAsync_AnswerIsComplete_AsksWhatIsLeft()
    {
        const string Script = """
            read prompt; echo '{"type":"result","is_error":false}'
            read asked; case "$asked" in *'"get_usage"'*) echo '{"type":"control_response","response":{"subtype":"success","request_id":"usage","response":{"rate_limits_available":true,"rate_limits":{"five_hour":{"utilization":38,"resets_at":null}}}}}';; esac
            cat
            """;
        var usage = new AgentUsage();
        var changed = new TaskCompletionSource();
        usage.Changed += changed.SetResult;
        await using var session = new ClaudeSession(new ProcessStartInfo(s_shell, ["-c", Script]), usage);

        await session.SendAsync("hi", [], TestContext.Current.CancellationToken);
        await changed.Task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);

        Assert.Equal(new AgentMeter("5 hours", string.Empty, 38, null), Assert.Single(usage.Meters));
    }

    [Fact]
    public async Task GiveAsync_ClaudeThatDoesNotSayItCan_LeavesTheMessageWithCanopy()
    {
        await using var session = Start("echo '{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"s\"}'; cat");
        await ReadUntilAsync(session, AgentEventKind.SessionStarted);

        Assert.False(await session.GiveAsync("m1", "hi", [], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TakeBackAsync_ProcessEnds_DoesNotWaitForever()
    {
        await using var session = Start("read line; exit 0");

        Assert.False(await session.TakeBackAsync("m1", TestContext.Current.CancellationToken).WaitAsync(s_timeout, TestContext.Current.CancellationToken));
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
