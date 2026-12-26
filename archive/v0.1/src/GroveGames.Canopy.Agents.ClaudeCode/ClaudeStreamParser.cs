using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using GroveGames.Canopy.Events;
using Microsoft.Extensions.Logging;

namespace GroveGames.Canopy.Agents.ClaudeCode;

/// <summary>What <see cref="ClaudeStreamParser.Parse"/> did with a line.</summary>
internal enum ParseOutcome
{
    /// <summary>A known event; zero or more Canopy events were produced.</summary>
    Handled,

    /// <summary>Valid JSON of a type Canopy doesn't use.</summary>
    Ignored,

    /// <summary>Not a JSON object.</summary>
    Malformed,
}

/// <summary>
/// Maps Claude Code <c>stream-json</c> output (recorded from 2.1.317) to Canopy events. One parser
/// follows one agent across process restarts, because three things depend on earlier lines:
/// <c>system/init</c> repeats every turn (reported once per session id), <c>total_cost_usd</c> is
/// cumulative per session (reported per turn), and rate-limit warnings repeat (reported on change).
/// Not thread-safe: one stdout loop feeds it.
/// </summary>
internal sealed class ClaudeStreamParser
{
    public const string Source = "claude-code";

    private const int MaxSummaryLength = 120;
    private static readonly JsonElement s_omittedInput = CreateOmittedInput();

    private readonly string _workingDirectory;
    private readonly int _maxEventBytes;
    private string? _sessionId;
    private string? _lastRateLimitMessage;
    private decimal _lastTotalCostUsd;
    private bool _costBaselineKnown;

    /// <param name="workingDirectory">Project folder; file paths under it are shown relative.</param>
    /// <param name="maxEventBytes">Tool outputs and messages are truncated to this many UTF-8 bytes.</param>
    /// <param name="resumingSession">
    /// True when the first process resumes a session from an earlier run: its first cumulative cost
    /// includes turns this parser never saw, so that turn's cost is reported as unknown.
    /// </param>
    public ClaudeStreamParser(string workingDirectory, int maxEventBytes, bool resumingSession)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxEventBytes, 256);

        _workingDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(workingDirectory));
        _maxEventBytes = maxEventBytes;
        _costBaselineKnown = !resumingSession;
    }

    /// <summary>Parses one stdout line, adding any resulting events to <paramref name="output"/>.</summary>
    public ParseOutcome Parse(ReadOnlySpan<byte> line, ICollection<CanopyEvent> output)
    {
        ArgumentNullException.ThrowIfNull(output);

        JsonDocument document;
        try
        {
            var reader = new Utf8JsonReader(line);
            document = JsonDocument.ParseValue(ref reader);
        }
        catch (JsonException)
        {
            return ParseOutcome.Malformed;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type"u8, out var type))
            {
                return ParseOutcome.Malformed;
            }

            if (type.ValueEquals("assistant"u8))
            {
                return ParseAssistant(root, output);
            }

            if (type.ValueEquals("user"u8))
            {
                return ParseUser(root, output);
            }

            if (type.ValueEquals("result"u8))
            {
                return ParseResult(root, output);
            }

            if (type.ValueEquals("system"u8))
            {
                return ParseSystem(root, output);
            }

            if (type.ValueEquals("rate_limit_event"u8))
            {
                return ParseRateLimit(root, output);
            }

            return ParseOutcome.Ignored;
        }
    }

    private static string? GetString(JsonElement element, ReadOnlySpan<byte> name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static bool GetBoolean(JsonElement element, ReadOnlySpan<byte> name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
    }

    private static string FirstLine(string text)
    {
        var span = text.AsSpan().Trim();
        var newLine = span.IndexOfAny('\r', '\n');
        if (newLine >= 0)
        {
            span = span[..newLine].TrimEnd();
        }

        return span.Length <= MaxSummaryLength
            ? span.ToString()
            : string.Concat(span[..(MaxSummaryLength - 1)], "…");
    }

    private static string DescribeWindow(string? rateLimitType)
    {
        return rateLimitType switch
        {
            "five_hour" => "5-hour",
            "seven_day" => "weekly",
            null => "usage",
            _ => rateLimitType.Replace('_', ' '),
        };
    }

    private static JsonElement CreateOmittedInput()
    {
        using var document = JsonDocument.Parse("""{"omitted":true}""");
        return document.RootElement.Clone();
    }

    private ParseOutcome ParseAssistant(JsonElement root, ICollection<CanopyEvent> output)
    {
        if (!TryGetContent(root, out var content))
        {
            return ParseOutcome.Ignored;
        }

        foreach (var block in content.EnumerateArray())
        {
            if (!block.TryGetProperty("type"u8, out var blockType))
            {
                continue;
            }

            if (blockType.ValueEquals("text"u8))
            {
                var text = GetString(block, "text"u8);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    output.Add(new AgentMessage(Truncate(text)));
                }
            }
            else if (blockType.ValueEquals("tool_use"u8))
            {
                var callId = GetString(block, "id"u8) ?? string.Empty;
                var tool = GetString(block, "name"u8) ?? "tool";
                var hasInput = block.TryGetProperty("input"u8, out var input) && input.ValueKind == JsonValueKind.Object;
                output.Add(new AgentToolStarted(
                    callId,
                    tool,
                    hasInput ? Summarize(input) : string.Empty,
                    hasInput ? CopyInput(input) : s_omittedInput));
            }
        }

        return ParseOutcome.Handled;
    }

    private ParseOutcome ParseUser(JsonElement root, ICollection<CanopyEvent> output)
    {
        if (!TryGetContent(root, out var content))
        {
            return ParseOutcome.Ignored;
        }

        var handled = false;
        foreach (var block in content.EnumerateArray())
        {
            if (!block.TryGetProperty("type"u8, out var blockType) || !blockType.ValueEquals("tool_result"u8))
            {
                continue;
            }

            handled = true;
            output.Add(new AgentToolCompleted(
                GetString(block, "tool_use_id"u8) ?? string.Empty,
                GetBoolean(block, "is_error"u8),
                Truncate(ReadToolResult(block))));
        }

        // Plain user text (for example "[Request interrupted by user]") is the CLI echoing context.
        return handled ? ParseOutcome.Handled : ParseOutcome.Ignored;
    }

    private ParseOutcome ParseResult(JsonElement root, ICollection<CanopyEvent> output)
    {
        long? durationMs = root.TryGetProperty("duration_ms"u8, out var duration) && duration.TryGetInt64(out var ms) ? ms : null;
        int? turns = root.TryGetProperty("num_turns"u8, out var numTurns) && numTurns.TryGetInt32(out var count) ? count : null;

        decimal? costUsd = null;
        if (root.TryGetProperty("total_cost_usd"u8, out var totalCost) && totalCost.TryGetDecimal(out var total))
        {
            if (_costBaselineKnown)
            {
                // A total below the baseline means a new session started; its total is all new.
                costUsd = total >= _lastTotalCostUsd ? total - _lastTotalCostUsd : total;
            }

            _lastTotalCostUsd = total;
            _costBaselineKnown = true;
        }

        output.Add(new AgentTurnCompleted(GetBoolean(root, "is_error"u8), durationMs, turns, costUsd));
        return ParseOutcome.Handled;
    }

    private ParseOutcome ParseSystem(JsonElement root, ICollection<CanopyEvent> output)
    {
        if (!root.TryGetProperty("subtype"u8, out var subtype))
        {
            return ParseOutcome.Ignored;
        }

        if (subtype.ValueEquals("init"u8))
        {
            var sessionId = GetString(root, "session_id"u8);
            if (!string.IsNullOrEmpty(sessionId) && !string.Equals(sessionId, _sessionId, StringComparison.Ordinal))
            {
                if (_sessionId is not null)
                {
                    // A different session's costs don't continue the old total.
                    _lastTotalCostUsd = 0;
                }

                _sessionId = sessionId;
                output.Add(new AgentSessionStarted(sessionId, GetString(root, "model"u8)));
            }

            return ParseOutcome.Handled;
        }

        if (subtype.ValueEquals("permission_denied"u8))
        {
            var tool = GetString(root, "tool_name"u8) ?? "A tool";
            output.Add(new LogEmitted(
                LogLevel.Warning,
                Source,
                $"Claude Code wasn't allowed to use {tool}: it needs approval, and approvals can't be given from the phone yet."));
            return ParseOutcome.Handled;
        }

        return ParseOutcome.Ignored;
    }

    private ParseOutcome ParseRateLimit(JsonElement root, ICollection<CanopyEvent> output)
    {
        if (!root.TryGetProperty("rate_limit_info"u8, out var info) || info.ValueKind != JsonValueKind.Object)
        {
            return ParseOutcome.Ignored;
        }

        var status = GetString(info, "status"u8);
        var window = DescribeWindow(GetString(info, "rateLimitType"u8));
        string? message = null;
        var level = LogLevel.Warning;

        if (status == "allowed_warning" && info.TryGetProperty("utilization"u8, out var utilization) && utilization.TryGetDouble(out var used))
        {
            message = string.Create(CultureInfo.InvariantCulture, $"Claude usage is at {used * 100:0}% of the {window} limit.");
        }
        else if (status == "rejected")
        {
            level = LogLevel.Error;
            message = info.TryGetProperty("resetsAt"u8, out var resetsAt) && resetsAt.TryGetInt64(out var seconds)
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"Claude's {window} usage limit is reached. It resets {DateTimeOffset.FromUnixTimeSeconds(seconds):yyyy-MM-dd HH:mm} UTC.")
                : $"Claude's {window} usage limit is reached.";
        }

        if (message is null)
        {
            _lastRateLimitMessage = null;
            return ParseOutcome.Handled;
        }

        if (!string.Equals(message, _lastRateLimitMessage, StringComparison.Ordinal))
        {
            _lastRateLimitMessage = message;
            output.Add(new LogEmitted(level, Source, message));
        }

        return ParseOutcome.Handled;
    }

    private bool TryGetContent(JsonElement root, out JsonElement content)
    {
        if (root.TryGetProperty("message"u8, out var message)
            && message.ValueKind == JsonValueKind.Object
            && message.TryGetProperty("content"u8, out content)
            && content.ValueKind == JsonValueKind.Array)
        {
            return true;
        }

        content = default;
        return false;
    }

    private string ReadToolResult(JsonElement block)
    {
        if (!block.TryGetProperty("content"u8, out var content))
        {
            return string.Empty;
        }

        if (content.ValueKind == JsonValueKind.String)
        {
            return content.GetString() ?? string.Empty;
        }

        if (content.ValueKind != JsonValueKind.Array)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (var part in content.EnumerateArray())
        {
            if (!part.TryGetProperty("type"u8, out var partType))
            {
                continue;
            }

            if (builder.Length > 0)
            {
                builder.Append('\n');
            }

            if (partType.ValueEquals("text"u8))
            {
                builder.Append(GetString(part, "text"u8));
            }
            else if (partType.ValueEquals("image"u8))
            {
                builder.Append("[image]");
            }

            if (builder.Length > _maxEventBytes)
            {
                break;
            }
        }

        return builder.ToString();
    }

    private string Summarize(JsonElement input)
    {
        ReadOnlySpan<string> keys = ["command", "file_path", "notebook_path", "path", "pattern", "url", "query", "description", "prompt"];
        foreach (var key in keys)
        {
            if (input.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString();
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                if (key is "file_path" or "notebook_path" or "path")
                {
                    text = MakeRelative(text);
                }

                return FirstLine(text);
            }
        }

        return string.Empty;
    }

    private string MakeRelative(string path)
    {
        if (path.Length > _workingDirectory.Length + 1
            && path.StartsWith(_workingDirectory, StringComparison.Ordinal)
            && path[_workingDirectory.Length] == Path.DirectorySeparatorChar)
        {
            return path[(_workingDirectory.Length + 1)..];
        }

        return path;
    }

    private JsonElement CopyInput(JsonElement input)
    {
        // Large inputs (a whole file for Write) would blow the event budget; the summary still says what it was.
        return JsonMarshal.GetRawUtf8Value(input).Length > _maxEventBytes ? s_omittedInput : input.Clone();
    }

    private string Truncate(string text)
    {
        if (text.Length * 3 <= _maxEventBytes)
        {
            return text;
        }

        var totalBytes = Encoding.UTF8.GetByteCount(text);
        if (totalBytes <= _maxEventBytes)
        {
            return text;
        }

        const int MarkerReserve = 64;
        var budget = _maxEventBytes - MarkerReserve;
        var keptBytes = 0;
        var index = 0;
        while (index < text.Length)
        {
            Rune.DecodeFromUtf16(text.AsSpan(index), out var rune, out var consumed);
            if (keptBytes + rune.Utf8SequenceLength > budget)
            {
                break;
            }

            keptBytes += rune.Utf8SequenceLength;
            index += consumed;
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{text.AsSpan(0, index)}\n… [truncated, {totalBytes - keptBytes} more bytes]");
    }
}
