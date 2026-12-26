using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace GroveGames.Canopy.Agents.ClaudeCode;

/// <summary>Claude Code settings (<c>Canopy:Agents:ClaudeCode</c>).</summary>
public sealed class ClaudeCodeAgentOptions
{
    /// <summary>Configuration section name, relative to <c>Canopy</c>.</summary>
    public const string SectionName = "Agents:ClaudeCode";

    /// <summary>Creates options with the defaults.</summary>
    public ClaudeCodeAgentOptions()
    {
        ExecutablePath = "claude";
        PermissionMode = "acceptEdits";
        PermissionPrompts = "none";
        AllowedTools = new List<string>();
        ExtraArguments = new List<string>();
        InterruptTimeoutSeconds = 10;
    }

    /// <summary>The <c>claude</c> executable, resolved through <c>PATH</c> when not absolute.</summary>
    [Required]
    public string ExecutablePath { get; set; }

    /// <summary><c>--permission-mode</c>. <c>bypassPermissions</c> is allowed but logged as a warning.</summary>
    [Required]
    [AllowedValues("acceptEdits", "auto", "bypassPermissions", "manual", "dontAsk", "plan")]
    public string PermissionMode { get; set; }

    /// <summary>
    /// <c>--permission-prompts</c>. <c>none</c> denies anything that would ask for approval;
    /// <c>host</c> waits for an answer Canopy can't give yet, so the turn would stall.
    /// </summary>
    [Required]
    [AllowedValues("none", "host")]
    public string PermissionPrompts { get; set; }

    /// <summary><c>--allowedTools</c>, one tool rule per entry, for example <c>Bash(unity:*)</c>.</summary>
    public List<string> AllowedTools { get; set; }

    /// <summary><c>--model</c>, or null for Claude Code's default.</summary>
    public string? Model { get; set; }

    /// <summary>Passed through after Canopy's own arguments.</summary>
    public List<string> ExtraArguments { get; set; }

    /// <summary>How long a graceful interrupt may take before the process tree is killed, in seconds.</summary>
    [Range(1, 300)]
    public int InterruptTimeoutSeconds { get; set; }

    /// <summary>True when this configuration turns off Claude Code's permission checks.</summary>
    public bool SkipsPermissionChecks()
    {
        if (string.Equals(PermissionMode, "bypassPermissions", StringComparison.Ordinal))
        {
            return true;
        }

        for (var i = 0; i < ExtraArguments.Count; i++)
        {
            var argument = ExtraArguments[i];
            if (argument is "--dangerously-skip-permissions" or "--allow-dangerously-skip-permissions")
            {
                return true;
            }

            if (argument == "--permission-mode"
                && i + 1 < ExtraArguments.Count
                && ExtraArguments[i + 1] == "bypassPermissions")
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Source-generated validator for <see cref="ClaudeCodeAgentOptions"/>.</summary>
[OptionsValidator]
internal sealed partial class ClaudeCodeAgentOptionsValidator : IValidateOptions<ClaudeCodeAgentOptions>;
