using System.Collections.Immutable;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Acp;

// Writes what goes into the parameters of a request.
internal static class AcpRequest
{
    private const int ProtocolVersion = 1;

    // The agent uses its own tools for files and commands, so it asks for permission the way it always does.
    public static void WriteInitialize(Utf8JsonWriter writer)
    {
        writer.WriteNumber("protocolVersion"u8, ProtocolVersion);
        writer.WriteStartObject("clientCapabilities"u8);
        writer.WriteStartObject("fs"u8);
        writer.WriteBoolean("readTextFile"u8, false);
        writer.WriteBoolean("writeTextFile"u8, false);
        writer.WriteEndObject();
        writer.WriteBoolean("terminal"u8, false);
        writer.WriteEndObject();
        writer.WriteStartObject("clientInfo"u8);
        writer.WriteString("name"u8, "canopy"u8);
        writer.WriteString("title"u8, "Canopy"u8);
        writer.WriteString("version"u8, typeof(AcpRequest).Assembly.GetName().Version?.ToString(3) ?? "0.0.0");
        writer.WriteEndObject();
    }

    public static void WriteSession(Utf8JsonWriter writer, string? sessionId, string directory, string instructions)
    {
        if (sessionId is not null)
        {
            writer.WriteString("sessionId"u8, sessionId);
        }

        writer.WriteString("cwd"u8, directory);
        writer.WriteStartArray("mcpServers"u8);
        writer.WriteEndArray();

        if (instructions.Length > 0)
        {
            writer.WriteStartObject("systemPrompt"u8);
            writer.WriteString("mode"u8, "append"u8);
            writer.WriteStartArray("content"u8);
            WriteText(writer, instructions);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
    }

    public static void WritePrompt(Utf8JsonWriter writer, string sessionId, string instructions, string text, ImmutableArray<string> files)
    {
        writer.WriteString("sessionId"u8, sessionId);
        writer.WriteStartArray("prompt"u8);

        if (instructions.Length > 0)
        {
            WriteText(writer, instructions);
        }

        if (text.Length > 0)
        {
            WriteText(writer, text);
        }

        foreach (var file in files)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "resource_link"u8);
            writer.WriteString("uri"u8, new Uri(file).AbsoluteUri);
            writer.WriteString("name"u8, Path.GetFileName(Path.TrimEndingDirectorySeparator(file)));
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    // Without an option the request counts as cancelled.
    public static void WriteOutcome(Utf8JsonWriter writer, string? optionId)
    {
        writer.WriteStartObject("outcome"u8);
        writer.WriteString("outcome"u8, optionId is null ? "cancelled"u8 : "selected"u8);

        if (optionId is not null)
        {
            writer.WriteString("optionId"u8, optionId);
        }

        writer.WriteEndObject();
    }

    private static void WriteText(Utf8JsonWriter writer, string text)
    {
        writer.WriteStartObject();
        writer.WriteString("type"u8, "text"u8);
        writer.WriteString("text"u8, text);
        writer.WriteEndObject();
    }
}
