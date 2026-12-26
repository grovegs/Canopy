using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Claude;

internal static class ClaudeToolText
{
    public static string DescribeActivity(string tool, JsonElement input)
    {
        return tool switch
        {
            "Edit" or "Write" or "NotebookEdit" => "Editing " + GetFileName(input),
            "Read" => "Reading " + GetFileName(input),
            "Bash" => GetString(input, "description"u8) ?? "Running a command",
            "Grep" or "Glob" or "ToolSearch" => "Searching",
            "WebSearch" or "WebFetch" => "Searching the web",
            "Task" or "Agent" => "Working with a helper",
            "ExitPlanMode" or "EnterPlanMode" => "Planning",
            _ => "Using " + tool,
        };
    }

    public static string DescribePermission(string tool, JsonElement input)
    {
        return tool switch
        {
            "Edit" or "Write" or "NotebookEdit" => $"Edit {GetFileName(input)}?",
            "Read" => $"Read {GetFileName(input)}?",
            "Bash" => "Run this command?",
            "ExitPlanMode" => "Start with this plan?",
            "EnterPlanMode" => "Make a plan first?",
            _ => $"Allow {tool}?",
        };
    }

    // Everything the user approves has to be visible, so an unknown tool shows its whole input.
    public static string DescribeInput(string tool, JsonElement input)
    {
        return tool switch
        {
            "ExitPlanMode" when GetString(input, "plan"u8) is { } plan => plan,
            "EnterPlanMode" => "Nothing is changed until you have agreed to the plan.",
            "Bash" when GetString(input, "command"u8) is { } command => command,
            "Read" when GetString(input, "file_path"u8) is { } path => path,
            "Write" when GetString(input, "file_path"u8) is { } path => $"{path}\n\n{GetString(input, "content"u8)}",
            "Edit" when GetString(input, "file_path"u8) is { } path => $"{path}\n\n- {GetString(input, "old_string"u8)}\n+ {GetString(input, "new_string"u8)}",
            _ => input.GetRawText(),
        };
    }

    public static string? GetString(JsonElement element, ReadOnlySpan<byte> name)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static string GetFileName(JsonElement input)
    {
        var path = GetString(input, "file_path"u8) ?? GetString(input, "notebook_path"u8);
        return string.IsNullOrEmpty(path) ? "a file" : Path.GetFileName(path);
    }
}
