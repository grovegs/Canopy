using System.Collections.Immutable;
using System.Text.Json;
using System.Threading.Channels;

namespace GroveGames.Canopy.Host.Agents.Acp;

internal sealed class AcpSession : IAgentSession
{
    private const int EventCapacity = 1024;
    private const int MaxChanges = 32;
    private const string OwnTurnPrefix = "remote-turn";
    private static readonly TimeSpan s_commandsTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_closeTimeout = TimeSpan.FromSeconds(2);

    private readonly AcpConnection _connection;
    private readonly AcpAgentInfo _info;
    private readonly AgentSessionOptions _start;
    private readonly AgentUsage _usage;
    private readonly Channel<AgentEvent> _events;
    private readonly Dictionary<string, AcpPermission> _permissions;
    private readonly Dictionary<string, string> _changes;
    private readonly Lock _lock;
    private readonly CancellationTokenSource _disposeSource;
    private readonly TaskCompletionSource _commandsReceived;
    private readonly Task<bool> _setup;
    private readonly Task _watchTask;
    private ImmutableArray<AgentOption> _options;
    private ImmutableArray<AgentCommand> _commands;
    private string _sessionId;
    private string _instructions;
    private string _messageId;
    private bool _canClose;
    private bool _hasOptions;
    private bool _hasText;
    private bool _canSteer;
    private bool _tellsUsage;
    private volatile bool _hasLeftOver;
    private volatile bool _isOwnTurn;
    private volatile bool _isSetUp;
    private volatile bool _isPrompting;
    private volatile bool _needsSignIn;
    private volatile bool _hasFailed;
    private volatile int _disposed;

    public ChannelReader<AgentEvent> Events => _events.Reader;
    public bool NeedsSignIn => _needsSignIn;
    public bool TellsUsage => _tellsUsage;

    public AcpSession(AcpConnection connection, AcpAgentInfo info, AgentSessionOptions options, AgentUsage usage)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(usage);

        _connection = connection;
        _info = info;
        _start = options;
        _usage = usage;
        _events = Channel.CreateBounded<AgentEvent>(new BoundedChannelOptions(EventCapacity) { SingleReader = true });
        _permissions = [];
        _changes = [];
        _lock = new Lock();
        _disposeSource = new CancellationTokenSource();
        _commandsReceived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _options = [];
        _commands = [];
        _sessionId = string.Empty;
        _instructions = string.Empty;
        _messageId = string.Empty;
        _connection.Receive(HandleAsync);
        _setup = SetUpAsync(_disposeSource.Token);
        _watchTask = WatchAsync(_disposeSource.Token);
    }

    public async Task<AcpOffer?> GetOfferAsync(TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        if (!await _setup.WaitAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        try
        {
            await _commandsReceived.Task.WaitAsync(s_commandsTimeout, timeProvider, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
        }

        return new AcpOffer(_options, _commands);
    }

    public async Task LoadUsageAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed == 1, this);

        var answer = await _connection.RequestAsync("quota/status", static _ => { }, cancellationToken).ConfigureAwait(false);

        if (!answer.IsError)
        {
            _usage.Set(AcpUsage.Read(answer.Result));
        }
    }

    public async Task SendAsync(string text, ImmutableArray<string> files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ObjectDisposedException.ThrowIf(_disposed == 1, this);

        if (!await _setup.WaitAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var instructions = text.StartsWith('/') ? string.Empty : _instructions;

        if (instructions.Length > 0)
        {
            _instructions = string.Empty;
        }

        _isPrompting = true;
        _ = PromptAsync(instructions, text, files);
    }

    public async Task<bool> GiveAsync(string id, string text, ImmutableArray<string> files, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(text);

        if (_disposed == 1 || !_isSetUp || !_isPrompting)
        {
            return false;
        }

        if (_canSteer)
        {
            var steered = await _connection.RequestAsync("_session/steering", writer => AcpRequest.WriteSteering(writer, _sessionId, text, files.IsDefault ? [] : files), cancellationToken).ConfigureAwait(false);

            if (steered.IsError || AgentJson.GetString(steered.Result, "outcome"u8) != "injected")
            {
                return false;
            }

            await _events.Writer.WriteAsync(AgentEvent.MessageTaken(id), cancellationToken).ConfigureAwait(false);
            return true;
        }

        if (!_info.TakesInterjections || !files.IsDefaultOrEmpty)
        {
            return false;
        }

        var answer = await _connection.RequestAsync(
            "_x.ai/interject",
            writer =>
            {
                WriteSessionId(writer);
                writer.WriteString("text"u8, text);
                writer.WriteString("interjectionId"u8, id);
            },
            cancellationToken).ConfigureAwait(false);
        return !answer.IsError && GetStatus(answer) == "queued";
    }

    public async Task<bool> TakeBackAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        if (_disposed == 1 || !_info.TakesInterjections)
        {
            return false;
        }

        var answer = await _connection.RequestAsync(
            "_x.ai/interject/withdraw",
            writer =>
            {
                WriteSessionId(writer);
                writer.WriteString("interjectionId"u8, id);
            },
            cancellationToken).ConfigureAwait(false);
        return !answer.IsError && GetStatus(answer) == "withdrawing";
    }

    public async Task InterruptAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed == 1, this);

        if (!_setup.IsCompleted)
        {
            _connection.Kill();
            return;
        }

        if (!await _setup.ConfigureAwait(false))
        {
            return;
        }

        foreach (var id in TakePermissions())
        {
            await _connection.AnswerAsync(id, static writer => AcpRequest.WriteOutcome(writer, null), cancellationToken).ConfigureAwait(false);
        }

        await _connection.NotifyAsync("session/cancel", WriteSessionId, cancellationToken).ConfigureAwait(false);
    }

    public Task AnswerAsync(string permissionId, AgentPermissionAnswer answer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(permissionId);

        AcpPermission permission;

        lock (_lock)
        {
            if (!_permissions.Remove(permissionId, out permission))
            {
                return Task.CompletedTask;
            }
        }

        return _connection.AnswerAsync(permissionId, writer => AcpRequest.WriteOutcome(writer, permission.Choose(answer)), cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        if (_canClose && _setup is { IsCompletedSuccessfully: true } && await _setup.ConfigureAwait(false) && !_connection.Completion.IsCompleted)
        {
            using var timeout = new CancellationTokenSource(s_closeTimeout);

            try
            {
                await _connection.RequestAsync("session/close", WriteSessionId, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        await _disposeSource.CancelAsync().ConfigureAwait(false);
        await _connection.DisposeAsync().ConfigureAwait(false);
        await _setup.ConfigureAwait(false);
        await _watchTask.ConfigureAwait(false);
        _disposeSource.Dispose();
    }

    private async Task<bool> SetUpAsync(CancellationToken cancellationToken)
    {
        try
        {
            var greeting = await _connection.RequestAsync("initialize", AcpRequest.WriteInitialize, cancellationToken).ConfigureAwait(false);

            if (greeting.IsError)
            {
                return await FailAsync(greeting, cancellationToken).ConfigureAwait(false);
            }

            _canSteer = AgentJson.Get(AgentJson.Get(AgentJson.Get(greeting.Result, "_meta"u8), "steering"u8), "supported"u8).ValueKind == JsonValueKind.True;
            var capabilities = AgentJson.Get(greeting.Result, "agentCapabilities"u8);
            _tellsUsage = AgentJson.Has(capabilities, "quota"u8);
            var answer = await OpenAsync(capabilities, cancellationToken).ConfigureAwait(false);

            if (answer.IsError)
            {
                return await FailAsync(answer, cancellationToken).ConfigureAwait(false);
            }

            if (_sessionId.Length == 0)
            {
                _sessionId = AgentJson.GetString(answer.Result, "sessionId"u8) ?? string.Empty;
            }

            _options = AcpOptions.Read(answer.Result, _info, out _hasOptions);
            await ChooseAsync(cancellationToken).ConfigureAwait(false);
            await _events.Writer.WriteAsync(AgentEvent.SessionStarted(_sessionId), cancellationToken).ConfigureAwait(false);
            _isSetUp = true;
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task<AcpResponse> OpenAsync(JsonElement capabilities, CancellationToken cancellationToken)
    {
        var features = AgentJson.Get(capabilities, "sessionCapabilities"u8);
        var takesInstructions = AgentJson.Has(features, "systemPrompt"u8);
        var systemPrompt = takesInstructions ? _start.Instructions : string.Empty;
        _canClose = AgentJson.Has(features, "close"u8);

        if (_start.SessionId is not { } sessionId)
        {
            _instructions = takesInstructions ? string.Empty : _start.Instructions;
            return await _connection.RequestAsync("session/new", writer => AcpRequest.WriteSession(writer, null, _start.WorkingDirectory, systemPrompt), cancellationToken).ConfigureAwait(false);
        }

        var canLoad = AgentJson.Has(capabilities, "loadSession"u8);
        var answer = AcpResponse.Lost();
        _sessionId = sessionId;

        if (AgentJson.Has(features, "resume"u8))
        {
            answer = await _connection.RequestAsync("session/resume", writer => AcpRequest.WriteSession(writer, sessionId, _start.WorkingDirectory, systemPrompt), cancellationToken).ConfigureAwait(false);

            if (!answer.IsError || answer.NeedsSignIn || answer.IsSessionLost || IsInUse(answer) || _connection.Completion.IsCompleted)
            {
                return answer;
            }
        }

        return canLoad ? await _connection.RequestAsync("session/load", writer => AcpRequest.WriteSession(writer, sessionId, _start.WorkingDirectory, systemPrompt), cancellationToken).ConfigureAwait(false) : answer;
    }

    private bool IsInUse(AcpResponse answer)
    {
        return answer.IsError && _info.LockError.Length > 0 && answer.Error.Contains(_info.LockError, StringComparison.Ordinal);
    }

    private async Task ChooseAsync(CancellationToken cancellationToken)
    {
        ImmutableArray<AgentSetting> chosen = _start.Settings.IsDefault ? [] : _start.Settings;

        foreach (var setting in chosen.OrderBy(static setting => setting.Id != AcpOptions.ModelId))
        {
            var option = AcpOptions.Find(_options, setting.Id);

            if (option.Value == setting.Value || !AcpOptions.Offers(option, setting.Value))
            {
                continue;
            }

            var (method, name) = _hasOptions ? ("session/set_config_option", "value") : setting.Id == AcpOptions.ModelId ? ("session/set_model", "modelId") : ("session/set_mode", "modeId");
            var answer = await _connection.RequestAsync(
                method,
                writer =>
                {
                    WriteSessionId(writer);

                    if (_hasOptions)
                    {
                        writer.WriteString("configId"u8, setting.Id);
                    }

                    writer.WriteString(name, setting.Value);
                },
                cancellationToken).ConfigureAwait(false);

            if (!answer.IsError)
            {
                var options = AcpOptions.ReadOptions(answer.Result, _info);
                _options = options.IsEmpty ? AcpOptions.Apply(_options, [setting]) : options;
            }
        }
    }

    private async Task<bool> FailAsync(AcpResponse answer, CancellationToken cancellationToken)
    {
        _hasFailed = true;
        _needsSignIn = answer.NeedsSignIn;
        var failure = answer.NeedsSignIn ? AgentEvent.SignInRequired()
            : _start.SessionId is not null && answer.IsSessionLost ? AgentEvent.SessionLost()
            : _start.SessionId is not null && IsInUse(answer) ? AgentEvent.SessionInUse()
            : AgentEvent.Stopped(answer.Error);
        await _events.Writer.WriteAsync(failure, cancellationToken).ConfigureAwait(false);
        return false;
    }

    private async Task PromptAsync(string instructions, string text, ImmutableArray<string> files)
    {
        try
        {
            var answer = await _connection.RequestAsync("session/prompt", writer => AcpRequest.WritePrompt(writer, _sessionId, instructions, text, files.IsDefault ? [] : files), _disposeSource.Token).ConfigureAwait(false);
            var goesOn = _hasLeftOver && !answer.NeedsSignIn;
            _isPrompting = goesOn;
            TakePermissions();

            if (_connection.Completion.IsCompleted)
            {
                return;
            }

            if (goesOn)
            {
                await CompleteTextAsync().ConfigureAwait(false);
                return;
            }

            var result = answer.NeedsSignIn ? AgentEvent.SignInRequired() : DescribeEnd(answer);
            await _events.Writer.WriteAsync(result, _disposeSource.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or ChannelClosedException)
        {
        }
    }

    private static AgentEvent DescribeEnd(AcpResponse answer)
    {
        if (answer.IsError)
        {
            return AgentEvent.TurnCompleted(true, answer.Error);
        }

        return AgentJson.GetString(answer.Result, "stopReason"u8) switch
        {
            "max_tokens" => AgentEvent.TurnCompleted(true, "The conversation is too long to go on. Start a new chat."),
            "max_turn_requests" => AgentEvent.TurnCompleted(true, "The agent stopped after many steps. Tell it to go on."),
            "refusal" => AgentEvent.TurnCompleted(true, "The agent does not want to do this."),
            "cancelled" => AgentEvent.TurnInterrupted(),
            _ => AgentEvent.TurnCompleted(false, string.Empty),
        };
    }

    private async Task WatchAsync(CancellationToken cancellationToken)
    {
        await _connection.Completion.ConfigureAwait(false);
        await _setup.ConfigureAwait(false);

        if (!_hasFailed && !cancellationToken.IsCancellationRequested)
        {
            try
            {
                await _events.Writer.WriteAsync(AgentEvent.Stopped(_connection.Error), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        _events.Writer.TryComplete();
    }

    private async ValueTask HandleAsync(JsonElement message)
    {
        var parameters = AgentJson.Get(message, "params"u8);
        var method = AgentJson.GetString(message, "method"u8);

        try
        {
            if (AgentJson.Has(message, "id"u8))
            {
                await HandleRequestAsync(method, AgentJson.Get(message, "id"u8).GetRawText(), parameters).ConfigureAwait(false);
            }
            else if (method == "session/update")
            {
                await HandleUpdateAsync(AgentJson.Get(parameters, "update"u8)).ConfigureAwait(false);
            }
            else if (method == "quota/status_update")
            {
                _usage.Set(AcpUsage.Read(parameters));
            }
            else if (_info.TakesInterjections && method == "_x.ai/session/steer_settled")
            {
                await SettleAsync(AgentJson.GetString(parameters, "interjectionId"u8) ?? string.Empty, AgentJson.GetString(parameters, "state"u8)).ConfigureAwait(false);
            }
            else if (_info.TakesInterjections && method == "_x.ai/queue/changed")
            {
                await FollowOwnTurnsAsync(parameters).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async ValueTask SettleAsync(string id, string? state)
    {
        if (state is not ("delivered" or "queued_for_next_turn"))
        {
            return;
        }

        if (state == "queued_for_next_turn")
        {
            _hasLeftOver = true;
            _isPrompting = true;
        }

        await _events.Writer.WriteAsync(AgentEvent.MessageTaken(id), _disposeSource.Token).ConfigureAwait(false);
    }

    private async ValueTask FollowOwnTurnsAsync(JsonElement queue)
    {
        if (AgentJson.GetString(queue, "runningPromptId"u8) is { } running)
        {
            _isOwnTurn = running.StartsWith(OwnTurnPrefix, StringComparison.Ordinal);
            return;
        }

        if (!_isOwnTurn || AgentJson.Get(queue, "entries"u8) is not { ValueKind: JsonValueKind.Array } entries || entries.GetArrayLength() > 0)
        {
            return;
        }

        _isOwnTurn = false;
        _hasLeftOver = false;
        _isPrompting = false;
        TakePermissions();
        await CompleteTextAsync().ConfigureAwait(false);
        await _events.Writer.WriteAsync(AgentEvent.TurnCompleted(false, string.Empty), _disposeSource.Token).ConfigureAwait(false);
    }

    private static string? GetStatus(AcpResponse answer)
    {
        return AgentJson.GetString(AgentJson.Get(answer.Result, "result"u8), "status"u8);
    }

    private async ValueTask HandleRequestAsync(string? method, string id, JsonElement parameters)
    {
        if (method != "session/request_permission")
        {
            await _connection.RefuseAsync(id, _disposeSource.Token).ConfigureAwait(false);
            return;
        }

        var permission = AcpPermission.Read(parameters);
        var tool = AgentJson.Get(parameters, "toolCall"u8);

        lock (_lock)
        {
            _permissions[id] = permission;
        }

        var text = !AcpToolText.HasChange(tool) && _changes.TryGetValue(AgentJson.GetString(tool, "toolCallId"u8) ?? string.Empty, out var change) ? change : AcpToolText.DescribeInput(tool);
        await _events.Writer.WriteAsync(AgentEvent.PermissionRequested(id, AcpToolText.DescribePermission(tool), text, permission.CanAlwaysAllow), _disposeSource.Token).ConfigureAwait(false);
    }

    private ValueTask HandleUpdateAsync(JsonElement update)
    {
        switch (AgentJson.GetString(update, "sessionUpdate"u8))
        {
            case "agent_message_chunk" when _isPrompting:
                return AddTextAsync(AgentJson.GetString(update, "messageId"u8) ?? string.Empty, AgentJson.GetString(AgentJson.Get(update, "content"u8), "text"u8));
            case "tool_call" when _isPrompting:
                KeepChange(update);
                return StartToolAsync(AcpToolText.DescribeActivity(update));
            case "available_commands_update":
                _commands = AcpOptions.ReadCommands(update, _info.SkipCommand);
                _commandsReceived.TrySetResult();
                return ValueTask.CompletedTask;
            case "current_mode_update":
                return ChangeAsync(AcpOptions.Apply(_options, [new AgentSetting(AgentOption.ModeId, AgentJson.GetString(update, "currentModeId"u8) ?? string.Empty)]));
            case "config_option_update":
                return ChangeAsync(AcpOptions.ReadOptions(update, _info));
            default:
                return ValueTask.CompletedTask;
        }
    }

    private void KeepChange(JsonElement tool)
    {
        if (!AcpToolText.HasChange(tool) || AgentJson.GetString(tool, "toolCallId"u8) is not { } id)
        {
            return;
        }

        if (_changes.Count == MaxChanges)
        {
            _changes.Clear();
        }

        _changes[id] = AcpToolText.DescribeInput(tool);
    }

    private async ValueTask AddTextAsync(string messageId, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        if (messageId != _messageId)
        {
            await CompleteTextAsync().ConfigureAwait(false);
            _messageId = messageId;
        }

        _hasText = true;
        await _events.Writer.WriteAsync(AgentEvent.TextReceived(text), _disposeSource.Token).ConfigureAwait(false);
    }

    private async ValueTask StartToolAsync(string? activity)
    {
        if (activity is null)
        {
            return;
        }

        await CompleteTextAsync().ConfigureAwait(false);
        await _events.Writer.WriteAsync(AgentEvent.ToolStarted(activity), _disposeSource.Token).ConfigureAwait(false);
    }

    private ValueTask CompleteTextAsync()
    {
        if (!_hasText)
        {
            return ValueTask.CompletedTask;
        }

        _hasText = false;
        return _events.Writer.WriteAsync(AgentEvent.MessageCompleted(), _disposeSource.Token);
    }

    private async ValueTask ChangeAsync(ImmutableArray<AgentOption> options)
    {
        if (!_isSetUp || options.IsEmpty)
        {
            return;
        }

        var before = _options;
        _options = options;

        foreach (var option in options)
        {
            if (AcpOptions.Find(before, option.Id) is { Id.Length: > 0 } known && known.Value != option.Value)
            {
                await _events.Writer.WriteAsync(AgentEvent.SettingChanged(option.Id, option.Value), _disposeSource.Token).ConfigureAwait(false);
            }
        }
    }

    private string[] TakePermissions()
    {
        lock (_lock)
        {
            string[] ids = [.. _permissions.Keys];
            _permissions.Clear();
            return ids;
        }
    }

    private void WriteSessionId(Utf8JsonWriter writer)
    {
        writer.WriteString("sessionId"u8, _sessionId);
    }
}
