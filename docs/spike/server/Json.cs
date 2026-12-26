using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GroveGames.RemoteDev.Relay;

/// <summary>Messages the phone sends: {"type":"chat","text":"..."}, {"type":"unity","action":"play"}, {"type":"interrupt"}.</summary>
public sealed record ClientMessage(string Type, string? Text, string? Action);

public sealed record ClientConfig(string GameViewPath, string[] UnityActions);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ClientMessage))]
[JsonSerializable(typeof(ClientConfig))]
internal sealed partial class RelayJson : JsonSerializerContext;

/// <summary>Server → phone events, written with Utf8JsonWriter (no reflection, AOT-safe).</summary>
internal static class Events
{
    /// <summary>One raw stream-json line from Claude, embedded as-is: {"type":"claude","event":{...}}.</summary>
    public static byte[] Claude(string rawLine)
    {
        try
        {
            return Write(w =>
            {
                w.WriteString("type", "claude");
                w.WritePropertyName("event");
                w.WriteRawValue(rawLine);
            });
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return Log(rawLine);
        }
    }

    public static byte[] User(string text) => Write(w =>
    {
        w.WriteString("type", "user");
        w.WriteString("text", text);
    });

    public static byte[] Status(bool running, string? sessionId) => Write(w =>
    {
        w.WriteString("type", "status");
        w.WriteBoolean("running", running);
        w.WriteString("sessionId", sessionId);
    });

    public static byte[] Unity(string action, bool ok, string output) => Write(w =>
    {
        w.WriteString("type", "unity");
        w.WriteString("action", action);
        w.WriteBoolean("ok", ok);
        w.WriteString("output", output);
    });

    public static byte[] Log(string text) => Write(w =>
    {
        w.WriteString("type", "log");
        w.WriteString("text", text);
    });

    /// <summary>Claude's input format: one user message per line.</summary>
    public static string ClaudeUserMessage(string text)
    {
        var bytes = Write(w =>
        {
            w.WriteString("type", "user");
            w.WriteStartObject("message");
            w.WriteString("role", "user");
            w.WriteStartArray("content");
            w.WriteStartObject();
            w.WriteString("type", "text");
            w.WriteString("text", text);
            w.WriteEndObject();
            w.WriteEndArray();
            w.WriteEndObject();
        });
        return System.Text.Encoding.UTF8.GetString(bytes);
    }

    private static byte[] Write(Action<Utf8JsonWriter> body)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            body(w);
            w.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
    }
}
