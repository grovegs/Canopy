using System.Collections.Immutable;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Acp;

internal static class AcpOptions
{
    public const string ModelId = "model";
    private const string ModeCategory = "mode";
    private const int MaxDescription = 160;

    public static ImmutableArray<AgentOption> Read(JsonElement answer, AcpAgentInfo info, out bool hasOptions)
    {
        var options = ReadOptions(answer, info);
        hasOptions = !options.IsEmpty;

        if (hasOptions)
        {
            return options;
        }

        var result = ImmutableArray.CreateBuilder<AgentOption>(2);
        Add(result, ModelId, "Model", AgentJson.Get(answer, "models"u8), "availableModels"u8, "modelId"u8, "currentModelId"u8, null);
        Add(result, AgentOption.ModeId, "Mode", AgentJson.Get(answer, "modes"u8), "availableModes"u8, "id"u8, "currentModeId"u8, info);
        return result.ToImmutable();
    }

    public static ImmutableArray<AgentOption> ReadOptions(JsonElement answer, AcpAgentInfo info)
    {
        var result = ImmutableArray.CreateBuilder<AgentOption>();

        foreach (var option in AgentJson.GetItems(answer, "configOptions"u8))
        {
            if (AgentJson.GetString(option, "type"u8) != "select" || AgentJson.GetString(option, "id"u8) is not { Length: > 0 } id)
            {
                continue;
            }

            var choices = ImmutableArray.CreateBuilder<AgentChoice>();
            var modeInfo = AgentJson.GetString(option, "category"u8) == ModeCategory ? info : null;
            var skip = modeInfo?.SkipMode ?? string.Empty;

            foreach (var choice in AgentJson.GetItems(option, "options"u8))
            {
                Add(choices, choice, "value"u8, skip);

                foreach (var grouped in AgentJson.GetItems(choice, "options"u8))
                {
                    Add(choices, grouped, "value"u8, skip);
                }
            }

            AddOption(result, id, AgentJson.GetString(option, "name"u8) ?? id, AgentJson.GetString(option, "currentValue"u8), choices, modeInfo);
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

    public static ImmutableArray<AgentOption> AddStartMode(ImmutableArray<AgentOption> options, AcpAgentInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        return info.ModeFlag.Length == 0 || info.Modes.IsEmpty ? options : [.. options.Where(static option => option.Id != AgentOption.ModeId), new AgentOption(AgentOption.ModeId, "Mode", info.Modes[0].Value, info.Modes)];
    }

    public static ImmutableArray<string> GetStartArguments(AcpAgentInfo info, ImmutableArray<AgentSetting> chosen)
    {
        ArgumentNullException.ThrowIfNull(info);

        var mode = chosen.IsDefault ? string.Empty : chosen.FirstOrDefault(static setting => setting.Id == AgentOption.ModeId).Value;
        return info.ModeFlag.Length > 0 && mode.Length > 0 && info.Modes.Any(choice => choice.Value == mode) ? [info.ModeFlag, mode, .. info.Arguments] : info.Arguments;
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

    private static void Add(ImmutableArray<AgentOption>.Builder result, string id, string name, JsonElement list, ReadOnlySpan<byte> items, ReadOnlySpan<byte> valueName, ReadOnlySpan<byte> current, AcpAgentInfo? modeInfo)
    {
        var choices = ImmutableArray.CreateBuilder<AgentChoice>();

        foreach (var item in AgentJson.GetItems(list, items))
        {
            Add(choices, item, valueName, modeInfo?.SkipMode ?? string.Empty);
        }

        AddOption(result, id, name, AgentJson.GetString(list, current), choices, modeInfo);
    }

    private static void Add(ImmutableArray<AgentChoice>.Builder choices, JsonElement choice, ReadOnlySpan<byte> valueName, string skip)
    {
        if (AgentJson.GetString(choice, valueName) is { Length: > 0 } value && value != skip)
        {
            choices.Add(new AgentChoice(value, AgentJson.GetString(choice, "name"u8) ?? value, Shorten(AgentJson.GetString(choice, "description"u8))));
        }
    }

    private static void AddOption(ImmutableArray<AgentOption>.Builder result, string id, string name, string? value, ImmutableArray<AgentChoice>.Builder choices, AcpAgentInfo? modeInfo)
    {
        if (value is not null && choices.Any(choice => choice.Value == value))
        {
            result.Add(new AgentOption(id, name, value, modeInfo is null ? choices.ToImmutable() : AgentModes.Arrange(choices.ToImmutable(), modeInfo.Modes)));
        }
    }

    private static string Shorten(string? text)
    {
        return text is null ? string.Empty : text.Length > MaxDescription ? string.Concat(text.AsSpan(0, MaxDescription), "…") : text;
    }
}
