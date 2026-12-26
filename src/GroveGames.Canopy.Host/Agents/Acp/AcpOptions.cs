using System.Collections.Immutable;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Acp;

// What the user can choose. Newer agents have options for everything, the others a list of models and one of modes.
internal static class AcpOptions
{
    public const string ModelId = "model";
    public const string ModeId = "mode";
    private const string ModeCategory = "mode";
    private const int MaxDescription = 160;

    // Reads the answer to a new or continued conversation.
    public static ImmutableArray<AgentOption> Read(JsonElement answer, string skipMode, out bool hasOptions)
    {
        var options = ReadOptions(answer, skipMode);
        hasOptions = !options.IsEmpty;

        if (hasOptions)
        {
            return options;
        }

        var result = ImmutableArray.CreateBuilder<AgentOption>(2);
        Add(result, ModelId, "Model", AgentJson.Get(answer, "models"u8), "availableModels"u8, "modelId"u8, "currentModelId"u8, string.Empty);
        Add(result, ModeId, "Mode", AgentJson.Get(answer, "modes"u8), "availableModes"u8, "id"u8, "currentModeId"u8, skipMode);
        return result.ToImmutable();
    }

    // The options for the model and the mode go by the same names for every agent.
    public static ImmutableArray<AgentOption> ReadOptions(JsonElement answer, string skipMode)
    {
        var result = ImmutableArray.CreateBuilder<AgentOption>();

        foreach (var option in AgentJson.GetItems(answer, "configOptions"u8))
        {
            if (AgentJson.GetString(option, "type"u8) != "select" || AgentJson.GetString(option, "id"u8) is not { Length: > 0 } id)
            {
                continue;
            }

            var choices = ImmutableArray.CreateBuilder<AgentChoice>();
            var skip = AgentJson.GetString(option, "category"u8) == ModeCategory ? skipMode : string.Empty;

            foreach (var choice in AgentJson.GetItems(option, "options"u8))
            {
                Add(choices, choice, "value"u8, skip);

                foreach (var grouped in AgentJson.GetItems(choice, "options"u8))
                {
                    Add(choices, grouped, "value"u8, skip);
                }
            }

            AddOption(result, id, AgentJson.GetString(option, "name"u8) ?? id, AgentJson.GetString(option, "currentValue"u8), choices);
        }

        return result.ToImmutable();
    }

    public static ImmutableArray<AgentCommand> ReadCommands(JsonElement update, string skipCommand)
    {
        var result = ImmutableArray.CreateBuilder<AgentCommand>();

        foreach (var command in AgentJson.GetItems(update, "availableCommands"u8))
        {
            if (AgentJson.GetString(command, "name"u8) is { Length: > 0 } name && name != skipCommand && !name.Contains(' ', StringComparison.Ordinal))
            {
                result.Add(new AgentCommand(name, Shorten(AgentJson.GetString(command, "description"u8))));
            }
        }

        return result.ToImmutable();
    }

    public static ImmutableArray<AgentOption> Apply(ImmutableArray<AgentOption> options, ImmutableArray<AgentSetting> chosen)
    {
        return [.. options.Select(option => Apply(option, chosen))];
    }

    public static AgentOption Find(ImmutableArray<AgentOption> options, string id)
    {
        return options.FirstOrDefault(option => option.Id == id);
    }

    public static bool Offers(AgentOption option, string value)
    {
        return option.Choices.Any(choice => choice.Value == value);
    }

    private static AgentOption Apply(AgentOption option, ImmutableArray<AgentSetting> chosen)
    {
        foreach (var setting in chosen)
        {
            if (setting.Id == option.Id && Offers(option, setting.Value))
            {
                return new AgentOption(option.Id, option.Name, setting.Value, option.Choices);
            }
        }

        return option;
    }

    private static void Add(ImmutableArray<AgentOption>.Builder result, string id, string name, JsonElement list, ReadOnlySpan<byte> items, ReadOnlySpan<byte> valueName, ReadOnlySpan<byte> current, string skip)
    {
        var choices = ImmutableArray.CreateBuilder<AgentChoice>();

        foreach (var item in AgentJson.GetItems(list, items))
        {
            Add(choices, item, valueName, skip);
        }

        AddOption(result, id, name, AgentJson.GetString(list, current), choices);
    }

    private static void Add(ImmutableArray<AgentChoice>.Builder choices, JsonElement choice, ReadOnlySpan<byte> valueName, string skip)
    {
        if (AgentJson.GetString(choice, valueName) is { Length: > 0 } value && value != skip)
        {
            choices.Add(new AgentChoice(value, AgentJson.GetString(choice, "name"u8) ?? value, Shorten(AgentJson.GetString(choice, "description"u8))));
        }
    }

    // A user who set the agent up to skip permissions sees no choice, instead of a wrong one.
    private static void AddOption(ImmutableArray<AgentOption>.Builder result, string id, string name, string? value, ImmutableArray<AgentChoice>.Builder choices)
    {
        if (value is not null && choices.Any(choice => choice.Value == value))
        {
            result.Add(new AgentOption(id, name, value, choices.ToImmutable()));
        }
    }

    private static string Shorten(string? text)
    {
        return text is null ? string.Empty : text.Length > MaxDescription ? string.Concat(text.AsSpan(0, MaxDescription), "…") : text;
    }
}
