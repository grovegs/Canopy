using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using GroveGames.Canopy.Agents.ClaudeCode;
using GroveGames.Canopy.Events;
using GroveGames.Canopy.Processes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GroveGames.Canopy.Agents.ClaudeCode.Tests;

public sealed class ClaudeCodeAgentTests
{
    private const string ProjectPath = "/projects/sample-game";
    private const string Instructions = "Use the unity CLI.";
    private const string Init = """{"type":"system","subtype":"init","session_id":"session-1","model":"claude-sonnet-5-5"}""";
    private const string Text = """{"type":"assistant","message":{"content":[{"type":"text","text":"Done."}]}}""";
    private const string Result = """{"type":"result","subtype":"success","is_error":false,"duration_ms":100,"num_turns":1,"total_cost_usd":0.01}""";
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task StartAsync_ResumeId_StartsClaudeInProjectWithStreamJsonArguments()
    {
        // Arrange
        var fixture = new Fixture();
        await using var agent = fixture.CreateAgent();

        // Act
        await agent.StartAsync("session-0", TestContext.Current.CancellationToken);

        // Assert
        var process = Assert.Single(fixture.Host.Started);
        Assert.Equal("claude", process.Spec.FileName);
        Assert.Equal(ProjectPath, process.Spec.WorkingDirectory);
        Assert.Equal(ClaudeCodeArguments.Build(fixture.Options, "session-0", Instructions), process.Spec.Arguments);
        Assert.Equal(AgentState.Idle, agent.State);
        Assert.Equal(
            [new AgentStateChanged(AgentState.Starting, null), new AgentStateChanged(AgentState.Idle, null)],
            fixture.Events.Published);
    }

    [Fact]
    public async Task SendAsync_Idle_WritesUserMessageAndReportsWorking()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var agent = await fixture.StartAgentAsync(cancellationToken);

        // Act
        await agent.SendAsync(Prompt("make the player jump 20% higher"), cancellationToken);

        // Assert
        var line = await fixture.Process.ReadStdinAsync(cancellationToken);
        using var json = JsonDocument.Parse(line);
        Assert.Equal("user", json.RootElement.GetProperty("type").GetString());
        var content = json.RootElement.GetProperty("message").GetProperty("content")[0];
        Assert.Equal("text", content.GetProperty("type").GetString());
        Assert.Equal("make the player jump 20% higher", content.GetProperty("text").GetString());
        Assert.Equal(AgentState.Working, agent.State);
        Assert.Contains(new PromptSubmitted("make the player jump 20% higher"), fixture.Events.Published);
    }

    [Fact]
    public async Task Output_FullTurn_PublishesMappedEventsAndReturnsToIdle()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var agent = await fixture.StartAgentAsync(cancellationToken);
        await agent.SendAsync(Prompt("hi"), cancellationToken);

        // Act
        fixture.Process.Emit(Init);
        fixture.Process.Emit(Text);
        fixture.Process.Emit(Result);
        await fixture.Events.WaitForAsync<AgentStateChanged>(e => e.State == AgentState.Idle && e.SessionId is not null, cancellationToken);

        // Assert
        Assert.Equal("session-1", agent.SessionId);
        Assert.Contains(new AgentSessionStarted("session-1", "claude-sonnet-5-5"), fixture.Events.Published);
        Assert.Contains(new AgentMessage("Done."), fixture.Events.Published);
        Assert.Contains(new AgentTurnCompleted(false, 100, 1, 0.01m), fixture.Events.Published);
    }

    [Fact]
    public async Task SendAsync_WhileWorking_QueuesUntilTurnCompletes()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var agent = await fixture.StartAgentAsync(cancellationToken);
        await agent.SendAsync(Prompt("first"), cancellationToken);
        _ = await fixture.Process.ReadStdinAsync(cancellationToken);

        // Act
        await agent.SendAsync(Prompt("second"), cancellationToken);
        var writtenWhileWorking = fixture.Process.StdinLineCount;
        fixture.Process.Emit(Result);
        var next = await fixture.Process.ReadStdinAsync(cancellationToken);

        // Assert
        Assert.Equal(1, writtenWhileWorking);
        Assert.Contains("\"second\"", next);
        Assert.Equal(AgentState.Working, agent.State);
        Assert.Contains(new PromptSubmitted("second"), fixture.Events.Published);
    }

    [Fact]
    public async Task InterruptAsync_Working_SendsControlRequestAndDropsWaitingPrompts()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var agent = await fixture.StartAgentAsync(cancellationToken);
        await agent.SendAsync(Prompt("first"), cancellationToken);
        await agent.SendAsync(Prompt("second"), cancellationToken);
        _ = await fixture.Process.ReadStdinAsync(cancellationToken);

        // Act
        await agent.InterruptAsync(cancellationToken);
        var line = await fixture.Process.ReadStdinAsync(cancellationToken);
        fixture.Process.Emit(Result);
        await fixture.Events.WaitForAsync<AgentStateChanged>(e => e.State == AgentState.Idle, cancellationToken, skip: 1);

        // Assert
        using var json = JsonDocument.Parse(line);
        Assert.Equal("control_request", json.RootElement.GetProperty("type").GetString());
        Assert.Equal("interrupt", json.RootElement.GetProperty("request").GetProperty("subtype").GetString());
        Assert.Equal(2, fixture.Process.StdinLineCount);
        Assert.Contains(new LogEmitted(LogLevel.Information, "claude-code", "Dropped 1 waiting prompt."), fixture.Events.Published);
    }

    [Fact]
    public async Task InterruptAsync_NoTurnEndBeforeTimeout_KillsProcessQuietly()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var agent = await fixture.StartAgentAsync(cancellationToken);
        await agent.SendAsync(Prompt("long task"), cancellationToken);
        await agent.InterruptAsync(cancellationToken);

        // Act
        fixture.Time.Advance(TimeSpan.FromSeconds(fixture.Options.InterruptTimeoutSeconds));
        await fixture.Events.WaitForAsync<AgentStateChanged>(e => e.State == AgentState.Stopped, cancellationToken);

        // Assert
        Assert.Equal(1, fixture.Process.KillCount);
        Assert.Contains(new AgentTurnCompleted(true, null, null, null), fixture.Events.Published);
        Assert.DoesNotContain(fixture.Events.Published, e => e is LogEmitted { Level: LogLevel.Error });
    }

    [Fact]
    public async Task InterruptAsync_Idle_WritesNothing()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var agent = await fixture.StartAgentAsync(cancellationToken);

        // Act
        await agent.InterruptAsync(cancellationToken);

        // Assert
        Assert.Equal(0, fixture.Process.StdinLineCount);
    }

    [Fact]
    public async Task ProcessExit_DuringTurn_EndsTurnWithErrorAndStops()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var agent = await fixture.StartAgentAsync(cancellationToken);
        await agent.SendAsync(Prompt("hi"), cancellationToken);

        // Act
        fixture.Process.Exit(1);
        await fixture.Events.WaitForAsync<AgentStateChanged>(e => e.State == AgentState.Stopped, cancellationToken);

        // Assert
        Assert.Contains(new AgentTurnCompleted(true, null, null, null), fixture.Events.Published);
        Assert.Contains(
            new LogEmitted(LogLevel.Error, "claude-code", "Claude Code exited with code 1. It starts again with the next prompt."),
            fixture.Events.Published);
        Assert.True(fixture.Process.Disposed);
    }

    [Fact]
    public async Task SendAsync_AfterProcessExited_RestartsWithResume()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var agent = await fixture.StartAgentAsync(cancellationToken);
        fixture.Process.Emit(Init);
        await fixture.Events.WaitForAsync<AgentSessionStarted>(_ => true, cancellationToken);
        fixture.Process.Exit(0);
        await fixture.Events.WaitForAsync<AgentStateChanged>(e => e.State == AgentState.Stopped, cancellationToken);

        // Act
        await agent.SendAsync(Prompt("again"), cancellationToken);

        // Assert
        Assert.Equal(2, fixture.Host.Started.Count);
        var arguments = fixture.Host.Started[1].Spec.Arguments;
        Assert.Equal("session-1", arguments[arguments.IndexOf("--resume") + 1]);
        Assert.Contains("\"again\"", await fixture.Host.Started[1].ReadStdinAsync(cancellationToken));
    }

    [Fact]
    public async Task StandardError_Line_PublishesInformationLog()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var agent = await fixture.StartAgentAsync(cancellationToken);

        // Act
        fixture.Process.EmitError("MCP server failed to start");
        var log = await fixture.Events.WaitForAsync<LogEmitted>(_ => true, cancellationToken);

        // Assert
        Assert.Equal(new LogEmitted(LogLevel.Information, "claude-code", "MCP server failed to start"), log);
    }

    [Fact]
    public async Task StartAsync_SkipsPermissionChecks_PublishesWarning()
    {
        // Arrange
        var fixture = new Fixture();
        fixture.Options.PermissionMode = "bypassPermissions";
        await using var agent = fixture.CreateAgent();

        // Act
        await agent.StartAsync(null, TestContext.Current.CancellationToken);

        // Assert
        var warning = Assert.IsType<LogEmitted>(fixture.Events.Published[0]);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("skip permission checks", warning.Text);
    }

    [Fact]
    public async Task DisposeAsync_Running_KillsProcess()
    {
        // Arrange
        var fixture = new Fixture();
        var agent = await fixture.StartAgentAsync(TestContext.Current.CancellationToken);

        // Act
        await agent.DisposeAsync();

        // Assert
        Assert.Equal(1, fixture.Process.KillCount);
        Assert.True(fixture.Process.Disposed);
    }

    /// <summary>
    /// Runs real Claude Code (two short turns, billed to the signed-in account). Explicit: only runs when asked for,
    /// for example <c>dotnet test --filter RealClaude -- xUnit.Explicit=only</c>, with <c>CANOPY_CLAUDE_PATH</c>
    /// and <c>CANOPY_SAMPLE_PROJECT</c> set. The project needs <c>Assets/Scripts/Player/JumpConfig.cs</c>.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task RealClaude_PromptThenResumeInNewProcess_ContinuesSameSession()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var executable = Environment.GetEnvironmentVariable("CANOPY_CLAUDE_PATH") ?? "claude";
        var project = Environment.GetEnvironmentVariable("CANOPY_SAMPLE_PROJECT")
            ?? throw new InvalidOperationException("Set CANOPY_SAMPLE_PROJECT to a sample Unity-style project.");
        var options = new ClaudeCodeAgentOptions { ExecutablePath = executable, Model = "sonnet", AllowedTools = ["Read"] };
        var firstEvents = new TestEventSink();
        var secondEvents = new TestEventSink();
        var realTimeout = TimeSpan.FromMinutes(3);

        // Act: first process.
        var first = new ClaudeCodeAgent(options, new AgentContext(project, "Keep answers to one sentence.", firstEvents), new ProcessHost(), TimeProvider.System, 16 * 1024, NullLogger.Instance);
        await first.StartAsync(null, cancellationToken);
        await first.SendAsync(Prompt("Read Assets/Scripts/Player/JumpConfig.cs and tell me the jump height."), cancellationToken);
        var firstTurn = await firstEvents.WaitForAsync<AgentTurnCompleted>(_ => true, cancellationToken, timeout: realTimeout);
        await firstEvents.WaitForAsync<AgentStateChanged>(e => e.State == AgentState.Idle, cancellationToken, skip: 1, timeout: realTimeout);
        var sessionId = first.SessionId;
        await first.DisposeAsync();

        // Act: second process resumes the session.
        var second = new ClaudeCodeAgent(options, new AgentContext(project, "Keep answers to one sentence.", secondEvents), new ProcessHost(), TimeProvider.System, 16 * 1024, NullLogger.Instance);
        await second.StartAsync(sessionId, cancellationToken);
        await second.SendAsync(Prompt("What jump height did you find earlier? Answer without reading any file."), cancellationToken);
        var secondTurn = await secondEvents.WaitForAsync<AgentTurnCompleted>(_ => true, cancellationToken, timeout: realTimeout);
        await second.DisposeAsync();

        // Assert
        Assert.False(firstTurn.IsError);
        Assert.NotNull(sessionId);
        Assert.Contains(firstEvents.Published, e => e is AgentToolStarted { Tool: "Read", Summary: "Assets/Scripts/Player/JumpConfig.cs" });
        Assert.Contains(firstEvents.Published, e => e is AgentToolCompleted { IsError: false });
        Assert.False(secondTurn.IsError);
        Assert.Equal(sessionId, second.SessionId);
        Assert.Null(secondTurn.CostUsd);
        Assert.DoesNotContain(secondEvents.Published, e => e is AgentToolStarted);
        Assert.Contains(secondEvents.Published, e => e is AgentMessage message && message.Text.Contains("2.5", StringComparison.Ordinal));

        TestContext.Current.SendDiagnosticMessage("First turn: " + string.Join(" | ", Describe(firstEvents.Published)));
        TestContext.Current.SendDiagnosticMessage("Second turn: " + string.Join(" | ", Describe(secondEvents.Published)));
    }

    private static List<string> Describe(List<CanopyEvent> events)
    {
        var descriptions = new List<string>(events.Count);
        foreach (var canopyEvent in events)
        {
            var text = canopyEvent.ToString() ?? string.Empty;
            descriptions.Add(text.Length <= 160 ? text : text[..160] + "…");
        }

        return descriptions;
    }

    private static AgentPrompt Prompt(string text)
    {
        return new AgentPrompt(text, []);
    }

    private sealed class Fixture
    {
        public Fixture()
        {
            Options = new ClaudeCodeAgentOptions();
            Host = new TestProcessHost();
            Events = new TestEventSink();
            Time = new TestTimeProvider();
        }

        public ClaudeCodeAgentOptions Options { get; }

        public TestProcessHost Host { get; }

        public TestEventSink Events { get; }

        public TestTimeProvider Time { get; }

        public TestHostedProcess Process => Host.Started[^1];

        public ClaudeCodeAgent CreateAgent()
        {
            return new ClaudeCodeAgent(
                Options,
                new AgentContext(ProjectPath, Instructions, Events),
                Host,
                Time,
                16 * 1024,
                NullLogger.Instance);
        }

        public async Task<ClaudeCodeAgent> StartAgentAsync(CancellationToken cancellationToken)
        {
            var agent = CreateAgent();
            await agent.StartAsync(null, cancellationToken);
            return agent;
        }
    }

    private sealed class TestProcessHost : IProcessHost
    {
        public TestProcessHost()
        {
            Started = new List<TestHostedProcess>();
        }

        public List<TestHostedProcess> Started { get; }

        public IHostedProcess Start(ProcessSpec spec)
        {
            var process = new TestHostedProcess(spec);
            Started.Add(process);
            return process;
        }
    }

    private sealed class TestHostedProcess : IHostedProcess
    {
        private readonly Channel<ReadOnlyMemory<byte>> _standardOutput;
        private readonly Channel<ReadOnlyMemory<byte>> _standardError;
        private readonly Channel<string> _stdin;
        private readonly TaskCompletionSource<int> _exited;
        private int _stdinLineCount;

        public TestHostedProcess(ProcessSpec spec)
        {
            Spec = spec;
            _standardOutput = Channel.CreateUnbounded<ReadOnlyMemory<byte>>();
            _standardError = Channel.CreateUnbounded<ReadOnlyMemory<byte>>();
            _stdin = Channel.CreateUnbounded<string>();
            _exited = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public ProcessSpec Spec { get; }

        public int Id => 4242;

        public ChannelReader<ReadOnlyMemory<byte>> StandardOutput => _standardOutput.Reader;

        public ChannelReader<ReadOnlyMemory<byte>> StandardError => _standardError.Reader;

        public Task<int> Exited => _exited.Task;

        public int StdinLineCount => Volatile.Read(ref _stdinLineCount);

        public int KillCount { get; private set; }

        public bool Disposed { get; private set; }

        public void Emit(string line)
        {
            _standardOutput.Writer.TryWrite(Encoding.UTF8.GetBytes(line));
        }

        public void EmitError(string line)
        {
            _standardError.Writer.TryWrite(Encoding.UTF8.GetBytes(line));
        }

        public void Exit(int exitCode)
        {
            _standardOutput.Writer.TryComplete();
            _standardError.Writer.TryComplete();
            _exited.TrySetResult(exitCode);
        }

        public Task<string> ReadStdinAsync(CancellationToken cancellationToken)
        {
            return _stdin.Reader.ReadAsync(cancellationToken).AsTask().WaitAsync(s_timeout, cancellationToken);
        }

        public ValueTask WriteLineAsync(ReadOnlyMemory<byte> line, CancellationToken cancellationToken)
        {
            if (_exited.Task.IsCompleted)
            {
                return ValueTask.FromException(new IOException("Broken pipe"));
            }

            Interlocked.Increment(ref _stdinLineCount);
            _stdin.Writer.TryWrite(Encoding.UTF8.GetString(line.Span));
            return ValueTask.CompletedTask;
        }

        public void Kill()
        {
            KillCount++;
            Exit(137);
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            Exit(137);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestEventSink : IEventSink
    {
        private readonly Lock _lock;
        private readonly List<CanopyEvent> _published;
        private readonly List<Waiter> _waiters;

        public TestEventSink()
        {
            _lock = new Lock();
            _published = new List<CanopyEvent>();
            _waiters = new List<Waiter>();
        }

        public List<CanopyEvent> Published
        {
            get
            {
                lock (_lock)
                {
                    return new List<CanopyEvent>(_published);
                }
            }
        }

        public void Publish(CanopyEvent canopyEvent)
        {
            lock (_lock)
            {
                _published.Add(canopyEvent);
                for (var i = _waiters.Count - 1; i >= 0; i--)
                {
                    if (_waiters[i].TryMatch(canopyEvent))
                    {
                        _waiters.RemoveAt(i);
                    }
                }
            }
        }

        /// <summary>Waits for an event matching <paramref name="predicate"/>, skipping the first <paramref name="skip"/> matches.</summary>
        public Task<T> WaitForAsync<T>(Func<T, bool> predicate, CancellationToken cancellationToken, int skip = 0, TimeSpan? timeout = null)
            where T : CanopyEvent
        {
            var waiter = new Waiter(e => e is T typed && predicate(typed), skip);
            lock (_lock)
            {
                foreach (var canopyEvent in _published)
                {
                    if (waiter.TryMatch(canopyEvent))
                    {
                        return Task.FromResult((T)waiter.Task.Result);
                    }
                }

                _waiters.Add(waiter);
            }

            return WaitAsync<T>(waiter.Task, timeout ?? s_timeout, cancellationToken);
        }

        private static async Task<T> WaitAsync<T>(Task<CanopyEvent> task, TimeSpan timeout, CancellationToken cancellationToken)
            where T : CanopyEvent
        {
            return (T)await task.WaitAsync(timeout, cancellationToken);
        }

        private sealed class Waiter
        {
            private readonly Func<CanopyEvent, bool> _predicate;
            private readonly TaskCompletionSource<CanopyEvent> _completion;
            private int _remainingSkips;

            public Waiter(Func<CanopyEvent, bool> predicate, int skip)
            {
                _predicate = predicate;
                _remainingSkips = skip;
                _completion = new TaskCompletionSource<CanopyEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            public Task<CanopyEvent> Task => _completion.Task;

            public bool TryMatch(CanopyEvent canopyEvent)
            {
                if (!_predicate(canopyEvent))
                {
                    return false;
                }

                if (_remainingSkips-- > 0)
                {
                    return false;
                }

                _completion.TrySetResult(canopyEvent);
                return true;
            }
        }
    }

    private sealed class TestTimeProvider : TimeProvider
    {
        private readonly Lock _lock;
        private readonly List<TestTimer> _timers;
        private DateTimeOffset _now;

        public TestTimeProvider()
        {
            _lock = new Lock();
            _timers = new List<TestTimer>();
            _now = new DateTimeOffset(2026, 11, 7, 10, 0, 0, TimeSpan.Zero);
        }

        public override DateTimeOffset GetUtcNow()
        {
            lock (_lock)
            {
                return _now;
            }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new TestTimer(this, callback, state);
            timer.Change(dueTime, period);
            return timer;
        }

        public void Advance(TimeSpan delta)
        {
            List<TestTimer> due;
            lock (_lock)
            {
                _now += delta;
                due = new List<TestTimer>();
                foreach (var timer in _timers)
                {
                    if (timer.DueAt is { } dueAt && dueAt <= _now)
                    {
                        timer.DueAt = null;
                        due.Add(timer);
                    }
                }
            }

            foreach (var timer in due)
            {
                timer.Fire();
            }
        }

        private void Schedule(TestTimer timer, TimeSpan dueTime)
        {
            lock (_lock)
            {
                timer.DueAt = dueTime == Timeout.InfiniteTimeSpan ? null : _now + dueTime;
                if (!_timers.Contains(timer))
                {
                    _timers.Add(timer);
                }
            }
        }

        private void Remove(TestTimer timer)
        {
            lock (_lock)
            {
                _timers.Remove(timer);
            }
        }

        private sealed class TestTimer : ITimer
        {
            private readonly TestTimeProvider _owner;
            private readonly TimerCallback _callback;
            private readonly object? _state;

            public TestTimer(TestTimeProvider owner, TimerCallback callback, object? state)
            {
                _owner = owner;
                _callback = callback;
                _state = state;
            }

            public DateTimeOffset? DueAt { get; set; }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                _owner.Schedule(this, dueTime);
                return true;
            }

            public void Fire()
            {
                _callback(_state);
            }

            public void Dispose()
            {
                _owner.Remove(this);
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
