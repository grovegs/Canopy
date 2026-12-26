using System.Text;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Acp;

internal static class AcpToolText
{
    // Null for what the agent only does with itself.
    public static string? DescribeActivity(JsonElement tool)
    {
        return AgentJson.GetString(tool, "kind"u8) switch
        {
            "edit" => "Editing " + GetFileName(tool),
            "delete" => "Deleting " + GetFileName(tool),
            "move" => "Moving " + GetFileName(tool),
            "read" => "Reading " + GetFileName(tool),
            "search" => "Searching",
            "execute" => "Running a command",
            "fetch" => "Searching the web",
            "switch_mode" => "Planning",
            "think" => null,
            _ => AgentJson.GetString(tool, "title"u8) is { Length: > 0 } title ? title : "Using a tool",
        };
    }

    public static string DescribePermission(JsonElement tool)
    {
        return AgentJson.GetString(tool, "kind"u8) switch
        {
            "edit" => $"Edit {GetFileName(tool)}?",
            "delete" => $"Delete {GetFileName(tool)}?",
            "move" => $"Move {GetFileName(tool)}?",
            "read" => $"Read {GetFileName(tool)}?",
            "execute" => "Run this command?",
            "switch_mode" => "Start with this plan?",
            _ => AgentJson.GetString(tool, "title"u8) is { Length: > 0 } title ? $"Allow {title}?" : "Allow this?",
        };
    }

    public static bool HasChange(JsonElement tool)
    {
        foreach (var content in AgentJson.GetItems(tool, "content"u8))
        {
            if (AgentJson.GetString(content, "type"u8) == "diff")
            {
                return true;
            }
        }

        return false;
    }

    // Everything the user approves has to be visible, so what is not known shows its whole input.
    public static string DescribeInput(JsonElement tool)
    {
        var text = new StringBuilder();
        var input = AgentJson.Get(tool, "rawInput"u8);

        if (AgentJson.GetString(tool, "kind"u8) == "execute")
        {
            Append(text, AgentJson.GetString(input, "command"u8) ?? AgentJson.GetString(tool, "title"u8));
        }

        foreach (var content in AgentJson.GetItems(tool, "content"u8))
        {
            if (AgentJson.GetString(content, "type"u8) == "diff")
            {
                Append(text, $"{AgentJson.GetString(content, "path"u8)}\n\n- {AgentJson.GetString(content, "oldText"u8)}\n+ {AgentJson.GetString(content, "newText"u8)}");
            }
            else
            {
                Append(text, AgentJson.GetString(AgentJson.Get(content, "content"u8), "text"u8));
            }
        }

        if (text.Length > 0)
        {
            return text.ToString();
        }

        foreach (var location in AgentJson.GetItems(tool, "locations"u8))
        {
            Append(text, AgentJson.GetString(location, "path"u8));
        }

        if (input.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
        {
            Append(text, input.GetRawText());
        }

        return text.Length > 0 ? text.ToString() : AgentJson.GetString(tool, "title"u8) ?? string.Empty;
    }

    private static void Append(StringBuilder text, string? part)
    {
        if (string.IsNullOrEmpty(part))
        {
            return;
        }

        if (text.Length > 0)
        {
            text.Append("\n\n");
        }

        text.Append(part);
    }

    private static string GetFileName(JsonElement tool)
    {
        string? name = null;

        foreach (var location in AgentJson.GetItems(tool, "locations"u8))
        {
            if (name is not null)
            {
                return "files";
            }

            name = Path.GetFileName(AgentJson.GetString(location, "path"u8));
        }

        return string.IsNullOrEmpty(name) ? "a file" : name;
    }
}
