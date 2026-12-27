using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Acp;

internal readonly struct AcpResponse
{
    private const int SignInRequiredCode = -32000;
    private const int NotFoundCode = -32002;

    private readonly JsonElement _result;
    private readonly int _errorCode;
    private readonly string? _error;

    public JsonElement Result => _result;
    public bool IsError => _error is not null;
    public string Error => _error ?? string.Empty;
    public bool NeedsSignIn => IsError && _errorCode == SignInRequiredCode;

    // Codex has a code for a conversation it no longer has. Gemini only says it in words.
    public bool IsSessionLost => IsError && (_errorCode == NotFoundCode || Error.Contains("session identifier", StringComparison.OrdinalIgnoreCase));

    private AcpResponse(JsonElement result, int errorCode, string? error)
    {
        _result = result;
        _errorCode = errorCode;
        _error = error;
    }

    public static AcpResponse Closed(string error)
    {
        return new AcpResponse(default, 0, error);
    }

    // The agent cannot continue any conversation.
    public static AcpResponse Lost()
    {
        return new AcpResponse(default, NotFoundCode, string.Empty);
    }

    // The message can be as little as "Internal error", with the reason next to it.
    public static AcpResponse Read(JsonElement message)
    {
        var error = AgentJson.Get(message, "error"u8);

        if (error.ValueKind != JsonValueKind.Object)
        {
            return new AcpResponse(AgentJson.Get(message, "result"u8).ValueKind == JsonValueKind.Undefined ? default : AgentJson.Get(message, "result"u8).Clone(), 0, null);
        }

        var data = AgentJson.Get(error, "data"u8);
        var text = AgentJson.GetString(data, "details"u8) ?? AgentJson.GetString(data, "message"u8) ?? AgentJson.GetString(error, "message"u8) ?? "The agent stopped because of an error.";
        var code = AgentJson.Get(error, "code"u8) is { ValueKind: JsonValueKind.Number } number && number.TryGetInt32(out var value) ? value : 0;
        return new AcpResponse(default, code, text);
    }
}
