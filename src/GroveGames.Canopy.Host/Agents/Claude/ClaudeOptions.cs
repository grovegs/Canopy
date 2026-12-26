using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Claude;

// The models the CLI offers this user, how hard each of them can think, whether it plans first, and its commands.
internal static class ClaudeOptions
{
    public const string ModeId = "mode";
    private const string ModelId = "model";
    private const string EffortId = "effort";
    private const string DefaultModel = "default";
    private const int MaxDescription = 160;
    private const string AskMode = "manual";
    private const string PlanMode = "plan";
    private const string SkipMode = "bypassPermissions";

    // Many of the built-in commands are about the terminal, or do what Canopy has a button for.
    private static readonly FrozenSet<string> s_commands = FrozenSet.Create("batch", "code-review", "compact", "context", "deep-research", "goal", "init", "recap", "security-review", "simplify", "usage", "verify");

    // Reads the answer to an initialize request. Null when there is none.
    public static ClaudeOffer? Read(string output)
    {
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                using var document = JsonDocument.Parse(line);

                if (document.RootElement.TryGetProperty("response"u8, out var envelope)
                    && envelope.TryGetProperty("response"u8, out var response)
                    && response.TryGetProperty("models"u8, out var models)
                    && models.ValueKind == JsonValueKind.Array)
                {
                    return new ClaudeOffer(ReadModels(models), ReadCommands(response), NameMode(ReadText(response, "current_permission_mode"u8)));
                }
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException)
            {
                // Another version, or something that is no message at all.
            }
        }

        return null;
    }

    // The CLI takes one name for the usual mode and reports it with another.
    public static string NameMode(string value)
    {
        return value is "default" or "" ? AskMode : value;
    }

    // How hard to think depends on the model, so the second option follows the first.
    public static ImmutableArray<AgentOption> Create(ClaudeOffer offer, ImmutableArray<AgentSetting> chosen)
    {
        ArgumentNullException.ThrowIfNull(offer);

        var options = ImmutableArray.CreateBuilder<AgentOption>(3);
        AddModel(options, offer.Models, chosen);
        AddMode(options, offer.Mode, chosen);
        return options.ToImmutable();
    }

    public static void AddArguments(List<string> arguments, ImmutableArray<AgentSetting> settings)
    {
        foreach (var setting in settings)
        {
            if (setting.Id is ModelId or EffortId && setting.Value.Length > 0)
            {
                arguments.AddRange(["--" + setting.Id, setting.Value]);
            }
            else if (setting.Id == ModeId && setting.Value != SkipMode)
            {
                // A continued conversation keeps its mode, so leaving it has to be said.
                arguments.AddRange(["--permission-mode", setting.Value]);
            }
        }
    }

    private static void AddModel(ImmutableArray<AgentOption>.Builder options, ImmutableArray<ClaudeModel> models, ImmutableArray<AgentSetting> chosen)
    {
        if (models.IsEmpty)
        {
            return;
        }

        var modelValue = Find(chosen, ModelId);
        var model = models.FirstOrDefault(model => model.Value == modelValue, models[0]);
        options.Add(new AgentOption(ModelId, "Model", model.Value, [.. models.Select(static model => new AgentChoice(model.Value, model.Name, model.Description))]));

        if (!model.Efforts.IsEmpty)
        {
            var effort = Find(chosen, EffortId);
            var choices = model.Efforts.Select(static value => new AgentChoice(value, NameEffort(value), string.Empty));
            options.Add(new AgentOption(EffortId, "Effort", model.Efforts.Contains(effort) ? effort : string.Empty, [new AgentChoice(string.Empty, "Default", string.Empty), .. choices]));
        }
    }

    // The user's own mode is there to go back to. Canopy never offers one that skips permissions.
    private static void AddMode(ImmutableArray<AgentOption>.Builder options, string own, ImmutableArray<AgentSetting> chosen)
    {
        if (own == SkipMode)
        {
            return;
        }

        var choices = ImmutableArray.CreateBuilder<AgentChoice>(3);

        foreach (var mode in new[] { own, AskMode, PlanMode }.Distinct())
        {
            var (name, description) = DescribeMode(mode);
            choices.Add(new AgentChoice(mode, name, description));
        }

        var value = Find(chosen, ModeId);
        options.Add(new AgentOption(ModeId, "Mode", choices.Any(choice => choice.Value == value) ? value : own, choices.ToImmutable()));
    }

    private static (string Name, string Description) DescribeMode(string mode)
    {
        return mode switch
        {
            AskMode => ("Ask first", "Asks before it changes a file or runs a command"),
            PlanMode => ("Plan first", "Changes nothing until you have agreed to a plan"),
            "acceptEdits" => ("Accept edits", "Changes files without asking, as in your Claude settings"),
            _ => ("Your settings", "Works as in your Claude settings"),
        };
    }

    private static ImmutableArray<AgentCommand> ReadCommands(JsonElement response)
    {
        if (!response.TryGetProperty("commands"u8, out var commands) || commands.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = ImmutableArray.CreateBuilder<AgentCommand>();

        foreach (var command in commands.EnumerateArray())
        {
            var name = ReadText(command, "name"u8);
            var isBuiltIn = command.TryGetProperty("builtin"u8, out var builtIn) && builtIn.ValueKind == JsonValueKind.True;

            if (name.Length > 0 && (!isBuiltIn || s_commands.Contains(name)))
            {
                var description = ReadText(command, "menuDescription"u8) is { Length: > 0 } text ? text : ReadText(command, "description"u8);
                result.Add(new AgentCommand(name, description.Length > MaxDescription ? string.Concat(description.AsSpan(0, MaxDescription), "…") : description));
            }
        }

        // The user's own commands first.
        return [.. result.OrderBy(static command => s_commands.Contains(command.Name)).ThenBy(static command => command.Name, StringComparer.Ordinal)];
    }

    private static ImmutableArray<ClaudeModel> ReadModels(JsonElement models)
    {
        var result = ImmutableArray.CreateBuilder<ClaudeModel>();
        var names = new Dictionary<string, string>();

        foreach (var model in models.EnumerateArray())
        {
            var value = ReadText(model, "value"u8);
            var name = ReadText(model, "displayName"u8);
            var description = ReadText(model, "description"u8);

            if (value.Length == 0)
            {
                continue;
            }

            // "Opus" is described as "Opus 5.6 · For complex work", which says more.
            var end = description.IndexOf(" · ", StringComparison.Ordinal);

            if (end > 0 && name.Length > 0 && description.StartsWith(name + " ", StringComparison.Ordinal))
            {
                name = description[..end];
            }

            names.TryAdd(value == DefaultModel ? string.Empty : ReadText(model, "resolvedModel"u8), name);
            result.Add(new ClaudeModel(value, name.Length > 0 ? name : value, description, ReadEfforts(model)));
        }

        for (var i = 0; i < result.Count; i++)
        {
            if (result[i].Value == DefaultModel)
            {
                var resolved = ReadText(models[i], "resolvedModel"u8);
                result[i] = new ClaudeModel(DefaultModel, resolved.Length > 0 && names.TryGetValue(resolved, out var name) ? $"Default ({name})" : "Default", result[i].Description, result[i].Efforts);
            }
        }

        return result.ToImmutable();
    }

    private static ImmutableArray<string> ReadEfforts(JsonElement model)
    {
        return model.TryGetProperty("supportedEffortLevels"u8, out var levels) && levels.ValueKind == JsonValueKind.Array
            ? [.. levels.EnumerateArray().Select(static level => level.GetString() ?? string.Empty).Where(static level => level.Length > 0)]
            : [];
    }

    private static string ReadText(JsonElement element, ReadOnlySpan<byte> name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;
    }

    private static string NameEffort(string value)
    {
        return value == "xhigh" ? "Extra high" : string.Concat(char.ToUpperInvariant(value[0]).ToString(), value.AsSpan(1));
    }

    private static string Find(ImmutableArray<AgentSetting> settings, string id)
    {
        return settings.FirstOrDefault(setting => setting.Id == id).Value;
    }
}
