using System.Buffers;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Claude;

internal sealed class ClaudeStreamParser
{
    private const string GiveCapability = "msg_lifecycle_v1";

    private readonly Dictionary<string, JsonElement> _permissions;
    private readonly Dictionary<string, TaskCompletionSource<bool>> _takeBacks;
    private readonly Lock _lock;
    private readonly AgentUsage _usage;
    private string? _mode;
    private bool _hasMode;
    private bool _isStreaming;
    private volatile bool _takesMessages;

    public bool TakesMessages => _takesMessages;

    public ClaudeStreamParser(AgentUsage usage, string mode = "")
    {
        ArgumentNullException.ThrowIfNull(usage);
        ArgumentNullException.ThrowIfNull(mode);

        _usage = usage;
        _mode = mode.Length > 0 ? mode : null;
        _permissions = [];
        _takeBacks = [];
        _lock = new Lock();
    }

    public void Parse(in ReadOnlySequence<byte> line, List<AgentEvent> output)
    {
        ArgumentNullException.ThrowIfNull(output);

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(line);
        }
        catch (JsonException)
        {
            return;
        }

        using (document)
        {
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type"u8, out var type))
            {
                return;
            }

            if (type.ValueEquals("control_request"u8))
            {
                ParseControlRequest(root, output);
            }
            else if (type.ValueEquals("control_response"u8))
            {
                ParseControlResponse(root);
            }
            else if (type.ValueEquals("result"u8))
            {
                ParseResult(root, output);
            }
            else if (type.ValueEquals("system"u8))
            {
                ParseSystem(root, output);
            }
            else if (type.ValueEquals("conversation_reset"u8))
            {
                output.Add(AgentEvent.Notice("Claude no longer remembers the messages above."));
            }
            else if (IsFromHelper(root))
            {
                return;
            }
            else if (type.ValueEquals("stream_event"u8))
            {
                ParseStreamEvent(root, output);
            }
            else if (type.ValueEquals("assistant"u8))
            {
                ParseAssistant(root, output);
            }
            else if (type.ValueEquals("user"u8) && root.TryGetProperty("isReplay"u8, out var isReplay) && isReplay.ValueKind == JsonValueKind.True && AgentJson.GetString(root, "uuid"u8) is { } messageId)
            {
                output.Add(AgentEvent.MessageTaken(messageId));
            }
        }
    }

    public bool TryTakePermission(string id, out JsonElement request)
    {
        ArgumentNullException.ThrowIfNull(id);

        lock (_lock)
        {
            return _permissions.Remove(id, out request);
        }
    }

    public Task<bool> ExpectTakeBack(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        lock (_lock)
        {
            if (!_takeBacks.TryGetValue(id, out var expected))
            {
                expected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _takeBacks.Add(id, expected);
            }

            return expected.Task;
        }
    }

    public void EndTakeBacks()
    {
        lock (_lock)
        {
            foreach (var expected in _takeBacks.Values)
            {
                expected.TrySetResult(false);
            }

            _takeBacks.Clear();
        }
    }

    private static bool IsFromHelper(JsonElement root)
    {
        return root.TryGetProperty("parent_tool_use_id"u8, out var parent) && parent.ValueKind == JsonValueKind.String;
    }

    private void ParseSystem(JsonElement root, List<AgentEvent> output)
    {
        var subtype = AgentJson.GetString(root, "subtype"u8);

        if (AgentJson.GetString(root, "permissionMode"u8) is { } reported && ClaudeOptions.NameMode(reported) is var mode && mode != _mode)
        {
            if (_mode is not null)
            {
                output.Add(AgentEvent.SettingChanged(AgentOption.ModeId, mode));
            }

            if (!_hasMode && ClaudeOptions.IsAuto(_mode))
            {
                output.Add(AgentEvent.Notice("Claude cannot use Auto with this model or these settings, so it asks first."));
            }

            _mode = mode;
        }

        if (subtype == "init")
        {
            _hasMode = true;
            _takesMessages = root.TryGetProperty("capabilities"u8, out var capabilities) && capabilities.ValueKind == JsonValueKind.Array && capabilities.EnumerateArray().Any(static capability => capability.ValueKind == JsonValueKind.String && capability.ValueEquals(GiveCapability));
        }

        if (subtype == "compact_boundary" && root.TryGetProperty("compact_metadata"u8, out var metadata) && AgentJson.GetString(metadata, "trigger"u8) == "manual")
        {
            output.Add(AgentEvent.Notice("Claude summarized the conversation to make room."));
        }

        if (subtype == "init" && AgentJson.GetString(root, "session_id"u8) is { Length: > 0 } id)
        {
            output.Add(AgentEvent.SessionStarted(id));
        }
    }

    private void ParseControlResponse(JsonElement root)
    {
        if (!root.TryGetProperty("response"u8, out var envelope) || AgentJson.GetString(envelope, "request_id"u8) is not { } id)
        {
            return;
        }

        if (id == ClaudeUsage.RequestId)
        {
            if (ClaudeUsage.TryRead(AgentJson.Get(envelope, "response"u8), out var meters))
            {
                _usage.Set(meters);
            }

            return;
        }

        lock (_lock)
        {
            if (_takeBacks.Remove(id, out var expected))
            {
                expected.TrySetResult(envelope.TryGetProperty("response"u8, out var response) && response.TryGetProperty("cancelled"u8, out var isCancelled) && isCancelled.ValueKind == JsonValueKind.True);
            }
        }
    }

    private static bool IsSessionLost(JsonElement root)
    {
        return root.TryGetProperty("errors"u8, out var errors)
            && errors.ValueKind == JsonValueKind.Array
            && errors.GetArrayLength() > 0
            && errors[0].ValueKind == JsonValueKind.String
            && errors[0].GetString()!.StartsWith("No conversation found", StringComparison.Ordinal);
    }

    private static void ParseResult(JsonElement root, List<AgentEvent> output)
    {
        if (IsSessionLost(root))
        {
            output.Add(AgentEvent.SessionLost());
            return;
        }

        var reason = AgentJson.GetString(root, "terminal_reason"u8);

        if (reason is not null && reason.StartsWith("aborted", StringComparison.Ordinal))
        {
            output.Add(AgentEvent.TurnInterrupted());
            return;
        }

        var isError = root.TryGetProperty("is_error"u8, out var error) && error.ValueKind == JsonValueKind.True;
        var text = isError ? AgentJson.GetString(root, "result"u8) ?? "The agent stopped because of an error." : string.Empty;
        output.Add(AgentEvent.TurnCompleted(isError, text));
    }

    private void ParseControlRequest(JsonElement root, List<AgentEvent> output)
    {
        var id = AgentJson.GetString(root, "request_id"u8);

        if (id is null
            || !root.TryGetProperty("request"u8, out var request)
            || AgentJson.GetString(request, "subtype"u8) != "can_use_tool"
            || AgentJson.GetString(request, "tool_name"u8) is not { } tool
            || !request.TryGetProperty("input"u8, out var input))
        {
            return;
        }

        lock (_lock)
        {
            _permissions[id] = request.Clone();
        }

        var canAlwaysAllow = request.TryGetProperty("permission_suggestions"u8, out var suggestions)
            && suggestions.ValueKind == JsonValueKind.Array
            && suggestions.GetArrayLength() > 0;
        output.Add(AgentEvent.PermissionRequested(
            id,
            ClaudeToolText.DescribePermission(tool, input),
            ClaudeToolText.DescribeInput(tool, input),
            canAlwaysAllow));
    }

    private void ParseStreamEvent(JsonElement root, List<AgentEvent> output)
    {
        if (root.TryGetProperty("event"u8, out var streamEvent)
            && streamEvent.TryGetProperty("delta"u8, out var delta)
            && AgentJson.GetString(delta, "text"u8) is { Length: > 0 } text)
        {
            _isStreaming = true;
            output.Add(AgentEvent.TextReceived(text));
        }
    }

    private void ParseAssistant(JsonElement root, List<AgentEvent> output)
    {
        if (AgentJson.GetString(root, "error"u8) == "authentication_failed")
        {
            output.Add(AgentEvent.SignInRequired());
            return;
        }

        if (!root.TryGetProperty("message"u8, out var message)
            || !message.TryGetProperty("content"u8, out var content)
            || content.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var block in content.EnumerateArray())
        {
            var type = AgentJson.GetString(block, "type"u8);

            if (type == "text" && AgentJson.GetString(block, "text"u8) is { Length: > 0 } text)
            {
                if (!_isStreaming)
                {
                    output.Add(AgentEvent.TextReceived(text));
                }

                _isStreaming = false;
                output.Add(AgentEvent.MessageCompleted());
            }
            else if (type == "tool_use" && AgentJson.GetString(block, "name"u8) is { } tool && block.TryGetProperty("input"u8, out var input))
            {
                output.Add(AgentEvent.ToolStarted(ClaudeToolText.DescribeActivity(tool, input)));
            }
        }
    }
}
