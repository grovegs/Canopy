using System.Buffers;
using System.Collections.Immutable;
using System.Text;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Claude;

internal static class ClaudeRequest
{
    public const string Initialize = """{"type":"control_request","request_id":"initialize","request":{"subtype":"initialize"}}""" + "\n";

    public static void WritePrompt(IBufferWriter<byte> output, string text, ImmutableArray<string> files, string id = "")
    {
        using (var json = new Utf8JsonWriter(output))
        {
            json.WriteStartObject();
            json.WriteString("type"u8, "user"u8);

            if (id.Length > 0)
            {
                json.WriteString("uuid"u8, id);
            }

            json.WriteStartObject("message"u8);
            json.WriteString("role"u8, "user"u8);
            json.WriteStartArray("content"u8);
            json.WriteStartObject();
            json.WriteString("type"u8, "text"u8);
            json.WriteString("text"u8, AddFiles(text, files));
            json.WriteEndObject();
            json.WriteEndArray();
            json.WriteEndObject();
            json.WriteEndObject();
        }

        output.Write("\n"u8);
    }

    public static void WriteUsage(IBufferWriter<byte> output)
    {
        output.Write(Encoding.UTF8.GetBytes(ClaudeUsage.Request));
    }

    public static void WriteInterrupt(IBufferWriter<byte> output, int id)
    {
        using (var json = new Utf8JsonWriter(output))
        {
            json.WriteStartObject();
            json.WriteString("type"u8, "control_request"u8);
            json.WriteString("request_id"u8, $"interrupt-{id}");
            json.WriteStartObject("request"u8);
            json.WriteString("subtype"u8, "interrupt"u8);
            json.WriteEndObject();
            json.WriteEndObject();
        }

        output.Write("\n"u8);
    }

    public static void WriteTakeBack(IBufferWriter<byte> output, string id)
    {
        using (var json = new Utf8JsonWriter(output))
        {
            json.WriteStartObject();
            json.WriteString("type"u8, "control_request"u8);
            json.WriteString("request_id"u8, id);
            json.WriteStartObject("request"u8);
            json.WriteString("subtype"u8, "cancel_async_message"u8);
            json.WriteString("message_uuid"u8, id);
            json.WriteEndObject();
            json.WriteEndObject();
        }

        output.Write("\n"u8);
    }

    public static void WriteAnswer(IBufferWriter<byte> output, string id, JsonElement request, AgentPermissionAnswer answer)
    {
        using (var json = new Utf8JsonWriter(output))
        {
            json.WriteStartObject();
            json.WriteString("type"u8, "control_response"u8);
            json.WriteStartObject("response"u8);
            json.WriteString("subtype"u8, "success"u8);
            json.WriteString("request_id"u8, id);
            json.WriteStartObject("response"u8);

            if (answer == AgentPermissionAnswer.Deny)
            {
                json.WriteString("behavior"u8, "deny"u8);
                json.WriteString("message"u8, "The user declined this."u8);
            }
            else
            {
                json.WriteString("behavior"u8, "allow"u8);
                json.WritePropertyName("updatedInput"u8);
                request.GetProperty("input"u8).WriteTo(json);

                if (answer == AgentPermissionAnswer.AlwaysAllow && request.TryGetProperty("permission_suggestions"u8, out var suggestions))
                {
                    json.WritePropertyName("updatedPermissions"u8);
                    suggestions.WriteTo(json);
                }
            }

            json.WriteEndObject();
            json.WriteEndObject();
            json.WriteEndObject();
        }

        output.Write("\n"u8);
    }

    private static string AddFiles(string text, ImmutableArray<string> files)
    {
        if (files.IsDefaultOrEmpty)
        {
            return text;
        }

        var result = new StringBuilder(text).Append('\n');

        foreach (var file in files)
        {
            result.Append(file.Contains('"') ? $"\n{file}" : $"\n@\"{file}\"");
        }

        return result.ToString();
    }
}
