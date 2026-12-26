using System.Buffers;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Claude;

internal sealed class ClaudeStreamParser
{
    private readonly Dictionary<string, JsonElement> _permissions;
    private readonly Lock _lock;
    private string? _mode;
    private bool _isStreaming;

    public ClaudeStreamParser()
    {
        _permissions = [];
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

    private static bool IsFromHelper(JsonElement root)
    {
        return root.TryGetProperty("parent_tool_use_id"u8, out var parent) && parent.ValueKind == JsonValueKind.String;
    }

    private void ParseSystem(JsonElement root, List<AgentEvent> output)
    {
        var subtype = ClaudeToolText.GetString(root, "subtype"u8);

        // The first one is how the session was started.
        if (ClaudeToolText.GetString(root, "permissionMode"u8) is { } mode && mode != _mode)
        {
            if (_mode is not null)
            {
                output.Add(AgentEvent.SettingChanged(ClaudeOptions.ModeId, ClaudeOptions.NameMode(mode)));
            }

            _mode = mode;
        }

        if (subtype == "compact_boundary" && root.TryGetProperty("compact_metadata"u8, out var metadata) && ClaudeToolText.GetString(metadata, "trigger"u8) == "manual")
        {
            output.Add(AgentEvent.Notice("Claude summarized the conversation to make room."));
        }

        if (subtype == "init" && ClaudeToolText.GetString(root, "session_id"u8) is { Length: > 0 } id)
        {
            output.Add(AgentEvent.SessionStarted(id));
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

        var reason = ClaudeToolText.GetString(root, "terminal_reason"u8);
        var wasInterrupted = reason is not null && reason.StartsWith("aborted", StringComparison.Ordinal);
        var isError = !wasInterrupted && root.TryGetProperty("is_error"u8, out var error) && error.ValueKind == JsonValueKind.True;
        var text = isError ? ClaudeToolText.GetString(root, "result"u8) ?? "The agent stopped because of an error." : string.Empty;
        output.Add(AgentEvent.TurnCompleted(isError, text));
    }

    private void ParseControlRequest(JsonElement root, List<AgentEvent> output)
    {
        var id = ClaudeToolText.GetString(root, "request_id"u8);

        if (id is null
            || !root.TryGetProperty("request"u8, out var request)
            || ClaudeToolText.GetString(request, "subtype"u8) != "can_use_tool"
            || ClaudeToolText.GetString(request, "tool_name"u8) is not { } tool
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
            && ClaudeToolText.GetString(delta, "text"u8) is { Length: > 0 } text)
        {
            _isStreaming = true;
            output.Add(AgentEvent.TextReceived(text));
        }
    }

    private void ParseAssistant(JsonElement root, List<AgentEvent> output)
    {
        if (ClaudeToolText.GetString(root, "error"u8) == "authentication_failed")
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
            var type = ClaudeToolText.GetString(block, "type"u8);

            if (type == "text" && ClaudeToolText.GetString(block, "text"u8) is { Length: > 0 } text)
            {
                // The finished block repeats what was streamed. Replies the CLI writes itself are not streamed.
                if (!_isStreaming)
                {
                    output.Add(AgentEvent.TextReceived(text));
                }

                _isStreaming = false;
                output.Add(AgentEvent.MessageCompleted());
            }
            else if (type == "tool_use" && ClaudeToolText.GetString(block, "name"u8) is { } tool && block.TryGetProperty("input"u8, out var input))
            {
                output.Add(AgentEvent.ToolStarted(ClaudeToolText.DescribeActivity(tool, input)));
            }
        }
    }
}
