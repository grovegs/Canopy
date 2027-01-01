using System.Collections.Immutable;
using System.Diagnostics;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Agents.Acp;

namespace GroveGames.Canopy.Host.Tests.Agents.Acp;

public sealed class AcpSessionTests : IDisposable
{
    private static readonly string s_shell = OperatingSystem.IsWindows() ? @"C:\Program Files\Git\bin\sh.exe" : "/bin/sh";

    private const string Replay = """
        while read -r line; do
          printf '%s\n' "$line" >> "$GOT"
          while read -r answer <&3; do
            printf '%s\n' "$answer"
            case "$answer" in *session/request_permission*) break;; *'"method"'*) ;; *) break;; esac
          done
        done
        """;

    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(60);

    private static readonly AcpAgentInfo s_older = new AcpAgentInfo("older", "Older", string.Empty, "older", [], string.Empty, new AgentSignInMethod("older", "Sign in"), "yolo", string.Empty);

    private readonly string _root;
    private readonly string _received;

    public AcpSessionTests()
    {
        _root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        _received = Path.Combine(_root, "received.jsonl");
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    private AcpSession Start(AcpAgentInfo info, string recording, string instructions = "", string? sessionId = null, params ImmutableArray<AgentSetting> settings)
    {
        var path = Path.Combine(_root, "recording.jsonl");
        File.WriteAllText(path, recording);
        var startInfo = new ProcessStartInfo(s_shell, ["-c", $"exec 3< '{path}'\n{Replay}"]);
        startInfo.Environment["GOT"] = _received;
        return new AcpSession(new AcpConnection(startInfo), info, new AgentSessionOptions("/game", instructions, sessionId, settings), new AgentUsage());
    }

    private AcpSession StartScript(AcpAgentInfo info, string script)
    {
        var startInfo = new ProcessStartInfo(s_shell, ["-c", script]);
        startInfo.Environment["GOT"] = _received;
        return new AcpSession(new AcpConnection(startInfo), info, new AgentSessionOptions("/game", string.Empty, null, []), new AgentUsage());
    }

    private string[] ReadReceived()
    {
        using var reader = new StreamReader(new FileStream(_received, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd().TrimEnd('\n').Split('\n');
    }

    private static string ReadRecording(string name)
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Agents", "Acp", "Recordings", name));
    }

    private static async Task<List<AgentEvent>> ReadUntilAsync(AcpSession session, AgentEventKind kind)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(s_timeout);
        var events = new List<AgentEvent>();

        do
        {
            events.Add(await session.Events.ReadAsync(timeout.Token));
        }
        while (events[^1].Kind != kind);

        return events;
    }

    private static string GetText(IEnumerable<AgentEvent> events)
    {
        return string.Concat(events.Where(static agentEvent => agentEvent.Kind == AgentEventKind.TextReceived).Select(static agentEvent => agentEvent.Text));
    }

    [Theory]
    [InlineData("codex.jsonl")]
    [InlineData("gemini.jsonl")]
    [InlineData("antigravity.jsonl")]
    public async Task SendAsync_RecordedConversation_ShowsTheReplyAndAsksBeforeAnEdit(string recording)
    {
        await using var session = Start(AcpAgentInfo.Codex, ReadRecording(recording));

        await session.SendAsync("hello", [], TestContext.Current.CancellationToken);
        var first = await ReadUntilAsync(session, AgentEventKind.TurnCompleted);
        await session.SendAsync("edit it", [], TestContext.Current.CancellationToken);
        var asked = await ReadUntilAsync(session, AgentEventKind.PermissionRequested);
        await session.AnswerAsync(asked[^1].Id, AgentPermissionAnswer.Allow, TestContext.Current.CancellationToken);
        var second = await ReadUntilAsync(session, AgentEventKind.TurnCompleted);

        Assert.Equal("11111111-2222-3333-4444-555555555555", first[0].Id);
        Assert.Equal("Hello there.", GetText(first));
        Assert.Contains(asked, static agentEvent => agentEvent.Title == "Editing README.md");
        Assert.Equal("Edit README.md?", asked[^1].Title);
        Assert.Contains("- # game", asked[^1].Text);
        Assert.Contains("+ # better game", asked[^1].Text);
        Assert.Equal(recording != "antigravity.jsonl", asked[^1].CanAlwaysAllow);
        Assert.Equal("Hello there.", GetText(second));
        Assert.False(second[^1].IsError);
        Assert.Matches("\"id\":(0|\"1\"),\"result\":\\{\"outcome\":\\{\"outcome\":\"selected\",\"optionId\":\"(allow_once|proceed_once|allow)\"", string.Join('\n', ReadReceived()));
    }

    [Fact]
    public async Task SendAsync_AgentTakesASystemPrompt_KeepsTheInstructionsOutOfTheConversation()
    {
        await using var session = Start(AcpAgentInfo.Codex, ReadRecording("codex.jsonl"), "Run the game first.");

        var root = OperatingSystem.IsWindows() ? "C:/" : "/";
        await session.SendAsync("hello", [$"{root}game/a b.png"], TestContext.Current.CancellationToken);
        await ReadUntilAsync(session, AgentEventKind.TurnCompleted);

        var received = ReadReceived();
        Assert.Contains("\"systemPrompt\":{\"mode\":\"append\",\"content\":[{\"type\":\"text\",\"text\":\"Run the game first.\"}]}", received[1]);
        Assert.EndsWith($"\"prompt\":[{{\"type\":\"text\",\"text\":\"hello\"}},{{\"type\":\"resource_link\",\"uri\":\"file:///{root.TrimStart('/')}game/a%20b.png\",\"name\":\"a b.png\"}}]}}}}", received[2]);
    }

    [Fact]
    public async Task SendAsync_AgentWithoutASystemPrompt_PutsTheInstructionsBeforeTheFirstMessageThatIsNoCommand()
    {
        await using var session = Start(s_older, ReadRecording("gemini.jsonl"), "Run the game first.");

        await session.SendAsync("/memory", [], TestContext.Current.CancellationToken);
        await ReadUntilAsync(session, AgentEventKind.TurnCompleted);
        await session.SendAsync("hello", [], TestContext.Current.CancellationToken);
        await ReadUntilAsync(session, AgentEventKind.PermissionRequested);

        var received = ReadReceived();
        Assert.DoesNotContain("systemPrompt", received[1]);
        Assert.EndsWith("\"prompt\":[{\"type\":\"text\",\"text\":\"/memory\"}]}}", received[2]);
        Assert.EndsWith("\"prompt\":[{\"type\":\"text\",\"text\":\"Run the game first.\"},{\"type\":\"text\",\"text\":\"hello\"}]}}", received[3]);
    }

    [Theory]
    [InlineData("codex.jsonl", "model mode collaboration_mode")]
    [InlineData("gemini.jsonl", "model mode")]
    [InlineData("grok.jsonl", "model")]
    [InlineData("antigravity.jsonl", "model thought_level mode")]
    public async Task GetOfferAsync_Recording_OffersNothingThatSkipsPermissions(string recording, string expected)
    {
        var info = recording[0] == 'a' ? AcpAgentInfo.Antigravity : recording[0] == 'c' ? AcpAgentInfo.Codex : recording[0] == 'g' && recording[1] == 'e' ? s_older : AcpAgentInfo.Grok;
        await using var session = Start(info, ReadRecording(recording));

        var offering = session.GetOfferAsync(TimeProvider.System, TestContext.Current.CancellationToken);
        await session.SendAsync("hello", [], TestContext.Current.CancellationToken);
        var offer = await offering;

        Assert.NotNull(offer);
        Assert.StartsWith(expected, string.Join(' ', offer.Options.Select(static option => option.Id)));
        Assert.All(offer.Options, static option => Assert.Contains(option.Choices, choice => choice.Value == option.Value));
        Assert.DoesNotContain(offer.Options.SelectMany(static option => option.Choices), static choice => choice.Value is "yolo" or "agent-full-access");
        Assert.NotEmpty(offer.Commands);
        Assert.DoesNotContain(offer.Commands, static command => command.Name is "always-approve" or "logout" || command.Name.Contains(' '));
    }

    [Theory]
    [InlineData("codex.jsonl", "read-only=Ask first,workspace-write=Accept edits,agent=Auto")]
    [InlineData("antigravity.jsonl", "default=Ask first,accept-edits=Accept edits,plan=Plan first")]
    [InlineData("gemini.jsonl", "default=Default,autoEdit=Auto Edit,plan=Plan")]
    public async Task GetOfferAsync_Modes_HaveTheNamesOfCanopy(string recording, string expected)
    {
        await using var session = Start(recording[0] == 'c' ? AcpAgentInfo.Codex : recording[0] == 'a' ? AcpAgentInfo.Antigravity : s_older, ReadRecording(recording));

        var offering = session.GetOfferAsync(TimeProvider.System, TestContext.Current.CancellationToken);
        await session.SendAsync("hello", [], TestContext.Current.CancellationToken);
        var offer = await offering;

        var modes = offer!.Options.Single(static option => option.Id == "mode").Choices;
        Assert.Equal(expected, string.Join(',', modes.Select(static choice => $"{choice.Value}={choice.Name}")));
        Assert.All(modes, static choice => Assert.NotEmpty(choice.Description));
    }

    [Fact]
    public async Task LoadUsageAsync_AgentTellsUsage_ShowsItAndFollowsChanges()
    {
        const string Script = """
            read line; echo '{"jsonrpc":"2.0","id":1,"result":{"agentCapabilities":{"quota":{}}}}'
            read line; echo '{"jsonrpc":"2.0","id":2,"result":{"sessionId":"s"}}'
            read line; printf '%s\n' "$line" >> "$GOT"
            echo '{"jsonrpc":"2.0","id":3,"result":{"pools":[{"poolId":"codex","meters":[{"meterId":"primary","usedPercent":38,"window":"PT5H"}]}]}}'
            read line; echo '{"jsonrpc":"2.0","method":"quota/status_update","params":{"pools":[{"poolId":"codex","meters":[{"meterId":"primary","usedPercent":40,"window":"PT5H"}]}]}}'
            echo '{"jsonrpc":"2.0","id":4,"result":{"stopReason":"end_turn"}}'
            cat
            """;
        var usage = new AgentUsage();
        var startInfo = new ProcessStartInfo(s_shell, ["-c", Script]);
        startInfo.Environment["GOT"] = _received;
        await using var session = new AcpSession(new AcpConnection(startInfo), AcpAgentInfo.Codex, new AgentSessionOptions("/game", string.Empty, null, []), usage);
        await ReadUntilAsync(session, AgentEventKind.SessionStarted);

        Assert.True(session.TellsUsage);
        await session.LoadUsageAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new AgentMeter("5 hours", string.Empty, 38, null), Assert.Single(usage.Meters));
        Assert.Contains("\"method\":\"quota/status\"", ReadReceived()[0]);

        await session.SendAsync("hello", [], TestContext.Current.CancellationToken);
        await ReadUntilAsync(session, AgentEventKind.TurnCompleted);
        Assert.Equal(40, Assert.Single(usage.Meters).Used);
    }

    [Fact]
    public async Task GetOfferAsync_ModelWasChosen_AsksWhatItOffers()
    {
        await using var session = Start(AcpAgentInfo.Grok, ReadRecording("grok.jsonl"), string.Empty, null, new AgentSetting("model", "grok-4.5"), new AgentSetting("mode", "gone"));

        var offer = await session.GetOfferAsync(TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.Equal("grok-4.5", offer?.Options[0].Value);
        Assert.EndsWith("\"method\":\"session/set_config_option\",\"params\":{\"sessionId\":\"11111111-2222-3333-4444-555555555555\",\"configId\":\"model\",\"value\":\"grok-4.5\"}}", ReadReceived()[^1]);
    }

    [Fact]
    public async Task GetOfferAsync_ChangesComeBeforeTheFirstRequest_StillOffers()
    {
        var path = Path.Combine(_root, "recording.jsonl");
        File.WriteAllText(path, ReadRecording("grok.jsonl"));
        var change = """{"jsonrpc":"2.0","method":"session/update","params":{"update":{"sessionUpdate":"config_option_update","configOptions":[{"id":"model","name":"Model","type":"select","currentValue":"a","options":[{"value":"a","name":"A"}]}]}}}""";
        var startInfo = new ProcessStartInfo(s_shell, ["-c", $"i=0; while [ $i -lt 2000 ]; do echo '{change}'; i=$((i+1)); done\nexec 3< '{path}'\n{Replay}"]);
        startInfo.Environment["GOT"] = _received;
        await using var session = new AcpSession(new AcpConnection(startInfo), AcpAgentInfo.Grok, new AgentSessionOptions("/game", string.Empty, null, []), new AgentUsage());

        var offer = await session.GetOfferAsync(TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.NotNull(offer);
    }

    [Theory]
    [InlineData("""{"code":-32002,"message":"Session not found: 1","data":{"sessionId":"1"}}""", AgentEventKind.SessionLost)]
    [InlineData("""{"code":-32000,"message":"Authentication required"}""", AgentEventKind.SignInRequired)]
    [InlineData("""{"code":-32603,"message":"Internal error","data":{"details":"No space left"}}""", AgentEventKind.Stopped)]
    public async Task SendAsync_ConversationDoesNotOpen_SaysWhy(string error, AgentEventKind expected)
    {
        var greeting = """{"jsonrpc":"2.0","id":1,"result":{"agentCapabilities":{"loadSession":true}}}""";
        await using var session = Start(s_older, $"{greeting}\n{{\"jsonrpc\":\"2.0\",\"id\":2,\"error\":{error}}}\n", string.Empty, "1");

        await session.SendAsync("hello", [], TestContext.Current.CancellationToken);

        await ReadUntilAsync(session, expected);
        Assert.Contains("\"method\":\"session/load\"", ReadReceived()[1]);
    }

    [Fact]
    public async Task SendAsync_ResumingDoesNotSayWhyItFailed_LoadsToFindOut()
    {
        var recording = """
            {"jsonrpc":"2.0","id":1,"result":{"agentCapabilities":{"loadSession":true,"sessionCapabilities":{"resume":{}}}}}
            {"jsonrpc":"2.0","id":2,"error":{"code":-32603,"message":"Failed to read session 1; retry, or load it with session/load"}}
            {"jsonrpc":"2.0","id":3,"error":{"code":-32002,"message":"Session not found: 1"}}

            """;
        await using var session = Start(AcpAgentInfo.Antigravity, recording.ReplaceLineEndings("\n"), string.Empty, "1");

        await session.SendAsync("hello", [], TestContext.Current.CancellationToken);

        await ReadUntilAsync(session, AgentEventKind.SessionLost);
        var received = ReadReceived();
        Assert.Contains("\"method\":\"session/resume\"", received[1]);
        Assert.Contains("\"method\":\"session/load\"", received[2]);
    }

    [Theory]
    [InlineData("codex", """{"code":-32600,"message":"Invalid request: This Codex session is in use by another Codex client (the Codex app, the CLI or an IDE extension). Close the session there or quit that client, then try again.","data":{"reason":"thread_active_writer","threadId":"1","details":"thread 1 already has an active writer"}}""")]
    [InlineData("grok", """{"code":-32600,"message":"Invalid request","data":{"code":"held_by_other_process","heldBy":"other_window","message":"session '1' is open in another grok process (pid 7). Switch to that grok to use it, or quit that grok, then try again here.","sourceKind":"daemon_native"}}""")]
    public async Task SendAsync_AnotherProgramHasTheConversation_SaysSoWithoutLoading(string agent, string error)
    {
        var greeting = """{"jsonrpc":"2.0","id":1,"result":{"agentCapabilities":{"loadSession":true,"sessionCapabilities":{"resume":{}}}}}""";
        await using var session = Start(agent == "grok" ? AcpAgentInfo.Grok : AcpAgentInfo.Codex, $"{greeting}\n{{\"jsonrpc\":\"2.0\",\"id\":2,\"error\":{error}}}\n", string.Empty, "1");

        await session.SendAsync("hello", [], TestContext.Current.CancellationToken);

        await ReadUntilAsync(session, AgentEventKind.SessionInUse);
        Assert.Equal(2, ReadReceived().Length);
    }

    [Theory]
    [InlineData("injected", true)]
    [InlineData("promptRequired", false)]
    public async Task GiveAsync_AgentThatCanBeSteered_TakesTheMessageAtOnceOrLeavesIt(string outcome, bool expected)
    {
        const string Script = """
            read a; echo '{"id":1,"result":{"protocolVersion":1,"agentInfo":{"name":"@agentclientprotocol/codex-acp","version":"2.18.0"},"agentCapabilities":{"_meta":{"authStatus":{}}},"_meta":{"steering":{"supported":true},"sessionRead":{"supported":true}}}}'
            read a; echo '{"id":2,"result":{"sessionId":"s1"}}'
            read a; read given; printf '%s\n' "$given" > "$GOT"
            echo '{"id":4,"result":{"outcome":"OUTCOME"}}'
            cat > /dev/null
            """;
        await using var session = StartScript(AcpAgentInfo.Codex, Script.Replace("OUTCOME", outcome));
        await session.SendAsync("hello", [], TestContext.Current.CancellationToken);

        Assert.Equal(expected, await session.GiveAsync("m1", "and lower", [], TestContext.Current.CancellationToken).WaitAsync(s_timeout, TestContext.Current.CancellationToken));

        Assert.Contains("\"method\":\"_session/steering\"", ReadReceived()[0]);
        Assert.EndsWith("\"_meta\":{\"steering\":{\"idleBehavior\":\"promptRequired\"}}}}", ReadReceived()[0]);

        if (expected)
        {
            Assert.Equal("m1", (await ReadUntilAsync(session, AgentEventKind.MessageTaken))[^1].Id);
        }
    }

    [Fact]
    public async Task GiveAsync_GrokEndsTheTurnFirst_IsOneTurnUntilItAnsweredEverything()
    {
        const string Script = """
            read a; echo '{"id":1,"result":{}}'
            read a; echo '{"id":2,"result":{"sessionId":"s1"}}'
            read a; read a; echo '{"id":4,"result":{"result":{"status":"queued"}}}'
            read a; echo '{"id":5,"result":{"result":{"status":"withdrawing"}}}'
            echo '{"method":"_x.ai/session/steer_settled","params":{"interjectionId":"m2","state":"cancelled"}}'
            echo '{"method":"_x.ai/session/steer_settled","params":{"interjectionId":"m1","state":"queued_for_next_turn"}}'
            echo '{"method":"_x.ai/queue/changed","params":{"entries":[]}}'
            echo '{"id":3,"result":{"stopReason":"end_turn"}}'
            echo '{"method":"_x.ai/queue/changed","params":{"entries":[],"runningPromptId":"remote-turn-1"}}'
            echo '{"method":"session/update","params":{"update":{"sessionUpdate":"agent_message_chunk","content":{"type":"text","text":"Lower too."}}}}'
            echo '{"method":"_x.ai/queue/changed","params":{"entries":[]}}'
            cat > /dev/null
            """;
        await using var session = StartScript(AcpAgentInfo.Grok, Script);
        await session.SendAsync("hello", [], TestContext.Current.CancellationToken);
        Assert.True(await session.GiveAsync("m1", "and lower", [], TestContext.Current.CancellationToken));
        Assert.True(await session.TakeBackAsync("m2", TestContext.Current.CancellationToken));

        var events = await ReadUntilAsync(session, AgentEventKind.TurnCompleted);

        Assert.Equal("m1", Assert.Single(events, static agentEvent => agentEvent.Kind == AgentEventKind.MessageTaken).Id);
        Assert.Equal("Lower too.", GetText(events));
    }

    [Fact]
    public async Task GiveAsync_AgentWithoutAWay_LeavesTheMessageWithCanopy()
    {
        await using var session = Start(AcpAgentInfo.Antigravity, ReadRecording("antigravity.jsonl"));
        await session.SendAsync("hello", [], TestContext.Current.CancellationToken);

        Assert.False(await session.GiveAsync("m1", "and lower", [], TestContext.Current.CancellationToken));
        Assert.False(await session.TakeBackAsync("m1", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InterruptAsync_WhileItAsks_CancelsTheQuestionAndTheTurn()
    {
        await using var session = Start(AcpAgentInfo.Codex, ReadRecording("codex.jsonl"));
        await session.SendAsync("hello", [], TestContext.Current.CancellationToken);
        await ReadUntilAsync(session, AgentEventKind.TurnCompleted);
        await session.SendAsync("edit it", [], TestContext.Current.CancellationToken);
        await ReadUntilAsync(session, AgentEventKind.PermissionRequested);

        await session.InterruptAsync(TestContext.Current.CancellationToken);
        await ReadUntilAsync(session, AgentEventKind.TurnCompleted);

        var received = string.Join('\n', ReadReceived());
        Assert.Contains("\"id\":0,\"result\":{\"outcome\":{\"outcome\":\"cancelled\"}}", received);
    }

    [Fact]
    public async Task Events_ProcessEnds_ReportsTheErrorItPrinted()
    {
        await using var session = new AcpSession(new AcpConnection(new ProcessStartInfo(s_shell, ["-c", "echo 'Error: it broke' >&2; echo '}' >&2; exit 1"])), AcpAgentInfo.Codex, new AgentSessionOptions("/game", string.Empty, null, []), new AgentUsage());

        var stopped = await ReadUntilAsync(session, AgentEventKind.Stopped);

        Assert.Equal("Error: it broke", stopped[^1].Text);
        await session.Events.Completion.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task InterruptAsync_AgentThatNeverAnswers_StopsIt()
    {
        await using var session = new AcpSession(new AcpConnection(new ProcessStartInfo(s_shell, ["-c", "exec sleep 60"])), AcpAgentInfo.Codex, new AgentSessionOptions("/game", string.Empty, null, []), new AgentUsage());

        await session.InterruptAsync(TestContext.Current.CancellationToken);

        await ReadUntilAsync(session, AgentEventKind.Stopped);
    }
}
