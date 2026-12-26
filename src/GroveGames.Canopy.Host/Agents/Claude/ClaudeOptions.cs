using System.Collections.Immutable;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Claude;

// The models the CLI offers this user, and how hard each of them can think.
internal static class ClaudeOptions
{
    private const string ModelId = "model";
    private const string EffortId = "effort";
    private const string DefaultModel = "default";

    // Reads the answer to an initialize request. Empty when the CLI gave none.
    public static ImmutableArray<ClaudeModel> ReadModels(string output)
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
                    return ReadModels(models);
                }
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException)
            {
                // Another version, or something that is no message at all.
            }
        }

        return [];
    }

    // How hard to think depends on the model, so the second option follows the first.
    public static ImmutableArray<AgentOption> Create(ImmutableArray<ClaudeModel> models, ImmutableArray<AgentSetting> chosen)
    {
        if (models.IsEmpty)
        {
            return [];
        }

        var modelValue = Find(chosen, ModelId);
        var model = models.FirstOrDefault(model => model.Value == modelValue, models[0]);
        var options = ImmutableArray.CreateBuilder<AgentOption>(2);
        options.Add(new AgentOption(ModelId, "Model", model.Value, [.. models.Select(static model => new AgentChoice(model.Value, model.Name, model.Description))]));

        if (!model.Efforts.IsEmpty)
        {
            var effort = Find(chosen, EffortId);
            var choices = model.Efforts.Select(static value => new AgentChoice(value, NameEffort(value), string.Empty));
            options.Add(new AgentOption(EffortId, "Effort", model.Efforts.Contains(effort) ? effort : string.Empty, [new AgentChoice(string.Empty, "Default", string.Empty), .. choices]));
        }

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
        }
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
