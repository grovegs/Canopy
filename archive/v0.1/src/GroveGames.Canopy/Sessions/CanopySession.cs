using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Threading.Channels;
using GroveGames.Canopy.Agents;
using GroveGames.Canopy.Commands;
using GroveGames.Canopy.Configuration;
using GroveGames.Canopy.Engines;
using GroveGames.Canopy.Events;
using Microsoft.Extensions.Logging;

namespace GroveGames.Canopy.Sessions;

/// <summary>
/// Host-neutral session: wires the agent to the engine, dispatches commands, and persists the
/// agent session id whenever the agent reports one.
/// </summary>
public sealed partial class CanopySession : ICanopySession
{
    private const string EventSource = "canopy";

    private readonly IAgentProvider _agentProvider;
    private readonly IEngineProvider _engineProvider;
    private readonly string _projectPath;
    private readonly IEventSink _events;
    private readonly ISessionStateStore _stateStore;
    private readonly ILogger<CanopySession> _logger;
    private readonly Channel<string> _sessionIds;
    private FrozenDictionary<string, EngineAction> _actions;
    private Task _persistLoop;
    private IEngine? _engine;
    private IAgent? _agent;
    private int _started;
    private volatile int _disposed;

    /// <summary>Creates a session. Nothing starts until <see cref="StartAsync"/>.</summary>
    public CanopySession(
        IAgentProvider agentProvider,
        IEngineProvider engineProvider,
        WorkspaceOptions workspace,
        IEventSink events,
        ISessionStateStore stateStore,
        ILogger<CanopySession> logger)
    {
        ArgumentNullException.ThrowIfNull(agentProvider);
        ArgumentNullException.ThrowIfNull(engineProvider);
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(stateStore);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentException.ThrowIfNullOrWhiteSpace(workspace.ProjectPath);

        _agentProvider = agentProvider;
        _engineProvider = engineProvider;
        _projectPath = workspace.ProjectPath;
        _stateStore = stateStore;
        _logger = logger;

        // Only the latest session id matters; older ones are dropped if persistence lags.
        _sessionIds = Channel.CreateBounded<string>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
        });
        _events = new SessionEventSink(events, _sessionIds.Writer);
        _actions = FrozenDictionary<string, EngineAction>.Empty;
        _persistLoop = Task.CompletedTask;
    }

    /// <inheritdoc />
    public IAgentProvider AgentProvider => _agentProvider;

    /// <inheritdoc />
    public IEngineProvider EngineProvider => _engineProvider;

    /// <inheritdoc />
    public IEngine Engine => _engine ?? throw new InvalidOperationException("The session has not been started.");

    /// <inheritdoc />
    public async ValueTask StartAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (Interlocked.Exchange(ref _started, 1) != 0)
        {
            throw new InvalidOperationException("The session has already been started.");
        }

        var engine = _engineProvider.Create(new EngineContext(_projectPath, _events));
        _engine = engine;
        _actions = CreateActionLookup(engine.Actions);
        await engine.StartAsync(cancellationToken).ConfigureAwait(false);

        var resumeSessionId = await _stateStore
            .GetAgentSessionIdAsync(_projectPath, cancellationToken)
            .ConfigureAwait(false);

        // Listen for session ids before the agent can report one.
        _persistLoop = PersistSessionIdsAsync();

        var agent = _agentProvider.Create(new AgentContext(_projectPath, engine.AgentInstructions, _events));
        _agent = agent;
        await agent.StartAsync(resumeSessionId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(ClientCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        var agent = _agent ?? throw new InvalidOperationException("The session has not been started.");

        try
        {
            switch (command)
            {
                case SubmitPrompt submit:
                    await SubmitPromptAsync(agent, submit.Text, cancellationToken).ConfigureAwait(false);
                    break;
                case InterruptAgent:
                    await InterruptAsync(agent, cancellationToken).ConfigureAwait(false);
                    break;
                case RunEngineAction run:
                    await RunActionAsync(Engine, run.ActionId, cancellationToken).ConfigureAwait(false);
                    break;
                default:
                    Publish(LogLevel.Warning, $"Unsupported command '{command.GetType().Name}'.");
                    break;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Publish(LogLevel.Error, exception.Message);
        }
    }

    /// <summary>Stops the agent, then the engine, then saves the last session id.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_agent is { } agent)
        {
            await agent.DisposeAsync().ConfigureAwait(false);
        }

        if (_engine is { } engine)
        {
            await engine.DisposeAsync().ConfigureAwait(false);
        }

        _sessionIds.Writer.TryComplete();
        await _persistLoop.ConfigureAwait(false);
    }

    private static FrozenDictionary<string, EngineAction> CreateActionLookup(ImmutableArray<EngineAction> actions)
    {
        var lookup = new Dictionary<string, EngineAction>(actions.Length, StringComparer.Ordinal);
        foreach (var action in actions)
        {
            if (!lookup.TryAdd(action.Id, action))
            {
                throw new InvalidOperationException($"The engine declares action '{action.Id}' more than once.");
            }
        }

        return lookup.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private ValueTask SubmitPromptAsync(IAgent agent, string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            Publish(LogLevel.Warning, "Ignored an empty prompt.");
            return ValueTask.CompletedTask;
        }

        return agent.SendAsync(new AgentPrompt(text, ImmutableArray<AgentAttachment>.Empty), cancellationToken);
    }

    private ValueTask InterruptAsync(IAgent agent, CancellationToken cancellationToken)
    {
        if ((_agentProvider.Capabilities & AgentCapabilities.Interrupt) == 0)
        {
            Publish(LogLevel.Warning, $"{_agentProvider.DisplayName} can't be interrupted.");
            return ValueTask.CompletedTask;
        }

        return agent.InterruptAsync(cancellationToken);
    }

    private async ValueTask RunActionAsync(IEngine engine, string actionId, CancellationToken cancellationToken)
    {
        if (!_actions.ContainsKey(actionId))
        {
            _events.Publish(new EngineActionCompleted(actionId, false, $"Unknown action '{actionId}'."));
            return;
        }

        EngineActionResult result;
        try
        {
            result = await engine.RunActionAsync(actionId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            result = new EngineActionResult(false, exception.Message);
        }

        _events.Publish(new EngineActionCompleted(actionId, result.Success, result.Output));
    }

    private async Task PersistSessionIdsAsync()
    {
        await foreach (var sessionId in _sessionIds.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                await _stateStore
                    .SetAgentSessionIdAsync(_projectPath, sessionId, CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                LogPersistFailed(_logger, exception, _projectPath);
            }
        }
    }

    private void Publish(LogLevel level, string text)
    {
        _events.Publish(new LogEmitted(level, EventSource, text));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not save the agent session id for {ProjectPath}.")]
    private static partial void LogPersistFailed(ILogger logger, Exception exception, string projectPath);

    /// <summary>Forwards every event and notices the agent's session id on the way.</summary>
    private sealed class SessionEventSink : IEventSink
    {
        private readonly IEventSink _inner;
        private readonly ChannelWriter<string> _sessionIds;

        public SessionEventSink(IEventSink inner, ChannelWriter<string> sessionIds)
        {
            _inner = inner;
            _sessionIds = sessionIds;
        }

        public void Publish(CanopyEvent canopyEvent)
        {
            if (canopyEvent is AgentSessionStarted started)
            {
                _sessionIds.TryWrite(started.SessionId);
            }

            _inner.Publish(canopyEvent);
        }
    }
}
