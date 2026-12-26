using System.Collections.Immutable;

namespace GroveGames.Canopy.Agents.ClaudeCode;

/// <summary>
/// Builds the <c>claude</c> command line. Flags verified against Claude Code 2.1.317 (<c>claude --help</c>).
/// </summary>
internal static class ClaudeCodeArguments
{
    public static ImmutableArray<string> Build(ClaudeCodeAgentOptions options, string? resumeSessionId, string? instructions)
    {
        ArgumentNullException.ThrowIfNull(options);

        var arguments = ImmutableArray.CreateBuilder<string>();
        arguments.Add("-p");
        arguments.Add("--input-format");
        arguments.Add("stream-json");
        arguments.Add("--output-format");
        arguments.Add("stream-json");
        arguments.Add("--verbose");
        arguments.Add("--permission-mode");
        arguments.Add(options.PermissionMode);
        arguments.Add("--permission-prompts");
        arguments.Add(options.PermissionPrompts);

        if (!string.IsNullOrWhiteSpace(options.Model))
        {
            arguments.Add("--model");
            arguments.Add(options.Model);
        }

        if (!string.IsNullOrWhiteSpace(resumeSessionId))
        {
            arguments.Add("--resume");
            arguments.Add(resumeSessionId);
        }

        if (!string.IsNullOrWhiteSpace(instructions))
        {
            arguments.Add("--append-system-prompt");
            arguments.Add(instructions);
        }

        foreach (var argument in options.ExtraArguments)
        {
            arguments.Add(argument);
        }

        // Variadic flag: last, so it can't swallow anything that follows.
        if (options.AllowedTools.Count > 0)
        {
            arguments.Add("--allowedTools");
            foreach (var tool in options.AllowedTools)
            {
                arguments.Add(tool);
            }
        }

        return arguments.ToImmutable();
    }
}
