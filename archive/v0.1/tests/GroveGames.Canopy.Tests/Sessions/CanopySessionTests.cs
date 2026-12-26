using System.Collections.Immutable;
using GroveGames.Canopy.Agents;
using GroveGames.Canopy.Commands;
using GroveGames.Canopy.Configuration;
using GroveGames.Canopy.Engines;
using GroveGames.Canopy.Events;
using GroveGames.Canopy.Sessions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GroveGames.Canopy.Tests.Sessions;

public sealed class CanopySessionTests
{
    private const string ProjectPath = "/projects/game";

    [Fact]
    public async Task StartAsync_Always_StartsEngineBeforeCreatingAgentWithItsInstructions()
    {
        // Arrange
        var fixture = new Fixture();
        await using var session = fixture.CreateSession();

        // Act
        await session.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["engine.create", "engine.start", "agent.create", "agent.start"], fixture.Calls);
        Assert.Equal(new AgentContext(ProjectPath, "Use the unity CLI.", fixture.AgentProvider.Context!.Events), fixture.AgentProvider.Context);
        Assert.Equal(ProjectPath, fixture.EngineProvider.Context!.ProjectPath);
    }

    [Fact]
    public async Task StartAsync_PersistedSessionId_ResumesAgent()
    {
        // Arrange
        var fixture = new Fixture();
        fixture.StateStore.SessionIds[ProjectPath] = "session-7";
        await using var session = fixture.CreateSession();

        // Act
        await session.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("session-7", fixture.AgentProvider.Agent!.ResumeSessionId);
    }

    [Fact]
    public async Task StartAsync_CalledTwice_Throws()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var session = fixture.CreateSession();
        await session.StartAsync(cancellationToken);

        // Act
        var exception = await Record.ExceptionAsync(() => session.StartAsync(cancellationToken).AsTask());

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public async Task HandleAsync_BeforeStart_Throws()
    {
        // Arrange
        var fixture = new Fixture();
        await using var session = fixture.CreateSession();

        // Act
        var exception = await Record.ExceptionAsync(
            () => session.HandleAsync(new SubmitPrompt("hi"), TestContext.Current.CancellationToken).AsTask());

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public async Task HandleAsync_SubmitPrompt_SendsPromptToAgent()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var session = fixture.CreateSession();
        await session.StartAsync(cancellationToken);

        // Act
        await session.HandleAsync(new SubmitPrompt("make the player jump 20% higher"), cancellationToken);

        // Assert
        var prompt = Assert.Single(fixture.AgentProvider.Agent!.Prompts);
        Assert.Equal("make the player jump 20% higher", prompt.Text);
        Assert.Empty(prompt.Attachments);
    }

    [Fact]
    public async Task HandleAsync_BlankPrompt_PublishesWarningWithoutSending()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var session = fixture.CreateSession();
        await session.StartAsync(cancellationToken);

        // Act
        await session.HandleAsync(new SubmitPrompt("   "), cancellationToken);

        // Assert
        Assert.Empty(fixture.AgentProvider.Agent!.Prompts);
        var log = Assert.IsType<LogEmitted>(Assert.Single(fixture.Events.Published));
        Assert.Equal(LogLevel.Warning, log.Level);
    }

    [Fact]
    public async Task HandleAsync_AgentThrows_PublishesErrorInsteadOfThrowing()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var session = fixture.CreateSession();
        await session.StartAsync(cancellationToken);
        fixture.AgentProvider.Agent!.SendFailure = new IOException("claude exited");

        // Act
        await session.HandleAsync(new SubmitPrompt("hi"), cancellationToken);

        // Assert
        Assert.Equal(new LogEmitted(LogLevel.Error, "canopy", "claude exited"), Assert.Single(fixture.Events.Published));
    }

    [Fact]
    public async Task HandleAsync_Interrupt_InterruptsAgent()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var session = fixture.CreateSession();
        await session.StartAsync(cancellationToken);

        // Act
        await session.HandleAsync(new InterruptAgent(), cancellationToken);

        // Assert
        Assert.Equal(1, fixture.AgentProvider.Agent!.InterruptCount);
    }

    [Fact]
    public async Task HandleAsync_InterruptUnsupported_PublishesWarningWithoutInterrupting()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture(AgentCapabilities.Resume);
        await using var session = fixture.CreateSession();
        await session.StartAsync(cancellationToken);

        // Act
        await session.HandleAsync(new InterruptAgent(), cancellationToken);

        // Assert
        Assert.Equal(0, fixture.AgentProvider.Agent!.InterruptCount);
        Assert.IsType<LogEmitted>(Assert.Single(fixture.Events.Published));
    }

    [Fact]
    public async Task HandleAsync_RunEngineAction_PublishesActionCompleted()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var session = fixture.CreateSession();
        await session.StartAsync(cancellationToken);

        // Act
        await session.HandleAsync(new RunEngineAction("play"), cancellationToken);

        // Assert
        Assert.Equal(["play"], fixture.EngineProvider.Engine!.ActionsRun);
        Assert.Equal(new EngineActionCompleted("play", true, "ran play"), Assert.Single(fixture.Events.Published));
    }

    [Fact]
    public async Task HandleAsync_UnknownAction_PublishesFailureWithoutCallingEngine()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var session = fixture.CreateSession();
        await session.StartAsync(cancellationToken);

        // Act
        await session.HandleAsync(new RunEngineAction("explode"), cancellationToken);

        // Assert
        Assert.Empty(fixture.EngineProvider.Engine!.ActionsRun);
        var completed = Assert.IsType<EngineActionCompleted>(Assert.Single(fixture.Events.Published));
        Assert.Equal("explode", completed.ActionId);
        Assert.False(completed.Success);
    }

    [Fact]
    public async Task HandleAsync_EngineActionThrows_PublishesFailedAction()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var session = fixture.CreateSession();
        await session.StartAsync(cancellationToken);
        fixture.EngineProvider.Engine!.ActionFailure = new InvalidOperationException("editor busy");

        // Act
        await session.HandleAsync(new RunEngineAction("play"), cancellationToken);

        // Assert
        Assert.Equal(new EngineActionCompleted("play", false, "editor busy"), Assert.Single(fixture.Events.Published));
    }

    [Fact]
    public async Task AgentSessionStarted_Published_IsForwardedAndPersisted()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        await using var session = fixture.CreateSession();
        await session.StartAsync(cancellationToken);
        var started = new AgentSessionStarted("session-9", "claude-opus-5-5");

        // Act
        fixture.AgentProvider.Context!.Events.Publish(started);
        var saved = await fixture.StateStore.Saved.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        // Assert
        Assert.Equal((ProjectPath, "session-9"), saved);
        Assert.Equal(started, Assert.Single(fixture.Events.Published));
    }

    [Fact]
    public async Task DisposeAsync_Started_DisposesAgentThenEngine()
    {
        // Arrange
        var fixture = new Fixture();
        var session = fixture.CreateSession();
        await session.StartAsync(TestContext.Current.CancellationToken);
        fixture.Calls.Clear();

        // Act
        await session.DisposeAsync();

        // Assert
        Assert.Equal(["agent.dispose", "engine.dispose"], fixture.Calls);
    }

    private sealed class Fixture
    {
        public Fixture(AgentCapabilities capabilities = AgentCapabilities.Interrupt | AgentCapabilities.Resume)
        {
            Calls = new List<string>();
            Events = new TestEventSink();
            StateStore = new TestSessionStateStore();
            AgentProvider = new TestAgentProvider(capabilities, Calls);
            EngineProvider = new TestEngineProvider(Calls);
        }

        public List<string> Calls { get; }

        public TestEventSink Events { get; }

        public TestSessionStateStore StateStore { get; }

        public TestAgentProvider AgentProvider { get; }

        public TestEngineProvider EngineProvider { get; }

        public CanopySession CreateSession()
        {
            return new CanopySession(
                AgentProvider,
                EngineProvider,
                new WorkspaceOptions { ProjectPath = ProjectPath },
                Events,
                StateStore,
                NullLogger<CanopySession>.Instance);
        }
    }

    private sealed class TestEventSink : IEventSink
    {
        private readonly Lock _lock;
        private readonly List<CanopyEvent> _published;

        public TestEventSink()
        {
            _lock = new Lock();
            _published = new List<CanopyEvent>();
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
            }
        }
    }

    private sealed class TestSessionStateStore : ISessionStateStore
    {
        public TestSessionStateStore()
        {
            SessionIds = new Dictionary<string, string>();
            Saved = new TaskCompletionSource<(string, string)>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public Dictionary<string, string> SessionIds { get; }

        public TaskCompletionSource<(string ProjectPath, string SessionId)> Saved { get; }

        public ValueTask<string?> GetAgentSessionIdAsync(string projectPath, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(SessionIds.TryGetValue(projectPath, out var id) ? id : null);
        }

        public ValueTask SetAgentSessionIdAsync(string projectPath, string sessionId, CancellationToken cancellationToken)
        {
            SessionIds[projectPath] = sessionId;
            Saved.TrySetResult((projectPath, sessionId));
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestAgentProvider : IAgentProvider
    {
        private readonly List<string> _calls;

        public TestAgentProvider(AgentCapabilities capabilities, List<string> calls)
        {
            Capabilities = capabilities;
            _calls = calls;
        }

        public string Id => "test-agent";

        public string DisplayName => "Test Agent";

        public AgentCapabilities Capabilities { get; }

        public AgentContext? Context { get; private set; }

        public TestAgent? Agent { get; private set; }

        public IAgent Create(AgentContext context)
        {
            _calls.Add("agent.create");
            Context = context;
            Agent = new TestAgent(_calls);
            return Agent;
        }
    }

    private sealed class TestAgent : IAgent
    {
        private readonly List<string> _calls;

        public TestAgent(List<string> calls)
        {
            _calls = calls;
            Prompts = new List<AgentPrompt>();
        }

        public AgentState State => AgentState.Idle;

        public string? SessionId => null;

        public string? ResumeSessionId { get; private set; }

        public List<AgentPrompt> Prompts { get; }

        public int InterruptCount { get; private set; }

        public Exception? SendFailure { get; set; }

        public ValueTask StartAsync(string? resumeSessionId, CancellationToken cancellationToken)
        {
            _calls.Add("agent.start");
            ResumeSessionId = resumeSessionId;
            return ValueTask.CompletedTask;
        }

        public ValueTask SendAsync(AgentPrompt prompt, CancellationToken cancellationToken)
        {
            if (SendFailure is not null)
            {
                return ValueTask.FromException(SendFailure);
            }

            Prompts.Add(prompt);
            return ValueTask.CompletedTask;
        }

        public ValueTask InterruptAsync(CancellationToken cancellationToken)
        {
            InterruptCount++;
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            _calls.Add("agent.dispose");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestEngineProvider : IEngineProvider
    {
        private readonly List<string> _calls;

        public TestEngineProvider(List<string> calls)
        {
            _calls = calls;
        }

        public string Id => "test-engine";

        public string DisplayName => "Test Engine";

        public EngineContext? Context { get; private set; }

        public TestEngine? Engine { get; private set; }

        public IEngine Create(EngineContext context)
        {
            _calls.Add("engine.create");
            Context = context;
            Engine = new TestEngine(_calls);
            return Engine;
        }
    }

    private sealed class TestEngine : IEngine
    {
        private readonly List<string> _calls;

        public TestEngine(List<string> calls)
        {
            _calls = calls;
            ActionsRun = new List<string>();
            Actions = [new EngineAction("play", "Play", EngineActionKind.Play)];
        }

        public ImmutableArray<EngineAction> Actions { get; }

        public GameViewEndpoint? GameView => null;

        public string? AgentInstructions => "Use the unity CLI.";

        public List<string> ActionsRun { get; }

        public Exception? ActionFailure { get; set; }

        public ValueTask StartAsync(CancellationToken cancellationToken)
        {
            _calls.Add("engine.start");
            return ValueTask.CompletedTask;
        }

        public ValueTask<EngineStatus> GetStatusAsync(CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(new EngineStatus(EngineState.Ready, null));
        }

        public ValueTask<EngineActionResult> RunActionAsync(string actionId, CancellationToken cancellationToken)
        {
            if (ActionFailure is not null)
            {
                return ValueTask.FromException<EngineActionResult>(ActionFailure);
            }

            ActionsRun.Add(actionId);
            return ValueTask.FromResult(new EngineActionResult(true, "ran " + actionId));
        }

        public ValueTask DisposeAsync()
        {
            _calls.Add("engine.dispose");
            return ValueTask.CompletedTask;
        }
    }
}
