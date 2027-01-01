using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Claude;

internal static class ClaudeOptions
{
    private const string ModelId = "model";
    private const string EffortId = "effort";
    private const string DefaultModel = "default";
    private const int MaxDescription = 160;
    private const string AskMode = "manual";
    private const string PlanMode = "plan";
    private const string EditsMode = "acceptEdits";
    private const string AutoMode = "auto";
    private const string SkipMode = "bypassPermissions";

    private static readonly ImmutableArray<AgentChoice> s_modes = [AgentModes.Create(AskMode, AgentModes.AskFirst), AgentModes.Create(EditsMode, AgentModes.AcceptEdits), AgentModes.Create(AutoMode, AgentModes.Auto), AgentModes.Create(PlanMode, AgentModes.PlanFirst)];
    private static readonly FrozenSet<string> s_commands = FrozenSet.Create("batch", "code-review", "compact", "context", "deep-research", "goal", "init", "recap", "security-review", "simplify", "usage", "verify");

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
            }
        }

        return null;
    }

    public static string FindMode(ImmutableArray<AgentSetting> settings)
    {
        return settings.IsDefaultOrEmpty ? string.Empty : Find(settings, AgentOption.ModeId);
    }

    public static bool IsAuto(string? mode)
    {
        return mode == AutoMode;
    }

    public static string NameMode(string value)
    {
        return value is "default" or "" ? AskMode : value;
    }

    public static ImmutableArray<AgentOption> Create(ClaudeOffer offer, ImmutableArray<AgentSetting> chosen)
    {
        ArgumentNullException.ThrowIfNull(offer);

        var options = ImmutableArray.CreateBuilder<AgentOption>(3);
        AddModel(options, offer.Models, chosen);
        AddMode(options, offer, chosen);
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
            else if (setting.Id == AgentOption.ModeId && setting.Value != SkipMode)
            {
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

    private static void AddMode(ImmutableArray<AgentOption>.Builder options, ClaudeOffer offer, ImmutableArray<AgentSetting> chosen)
    {
        if (offer.Mode == SkipMode)
        {
            return;
        }

        var modelValue = Find(chosen, ModelId);
        var hasAuto = !offer.Models.IsEmpty && offer.Models.FirstOrDefault(model => model.Value == modelValue, offer.Models[0]).HasAuto;
        ImmutableArray<AgentChoice> choices = [.. s_modes.Where(mode => mode.Value != AutoMode || hasAuto)];
        var own = offer.Mode == AutoMode && !hasAuto ? AskMode : offer.Mode;

        if (!choices.Any(choice => choice.Value == own))
        {
            choices = choices.Insert(0, AgentModes.Create(own, AgentModes.Own));
        }

        var value = Find(chosen, AgentOption.ModeId);
        options.Add(new AgentOption(AgentOption.ModeId, "Mode", choices.Any(choice => choice.Value == value) ? value : own, choices));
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

            var end = description.IndexOf(" · ", StringComparison.Ordinal);

            if (end > 0 && name.Length > 0 && description.StartsWith(name + " ", StringComparison.Ordinal))
            {
                name = description[..end];
            }

            names.TryAdd(value == DefaultModel ? string.Empty : ReadText(model, "resolvedModel"u8), name);
            result.Add(new ClaudeModel(value, name.Length > 0 ? name : value, description, ReadEfforts(model), AgentJson.Get(model, "supportsAutoMode"u8).ValueKind == JsonValueKind.True));
        }

        for (var i = 0; i < result.Count; i++)
        {
            if (result[i].Value == DefaultModel)
            {
                var resolved = ReadText(models[i], "resolvedModel"u8);
                result[i] = new ClaudeModel(DefaultModel, resolved.Length > 0 && names.TryGetValue(resolved, out var name) ? $"Default ({name})" : "Default", result[i].Description, result[i].Efforts, result[i].HasAuto);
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
