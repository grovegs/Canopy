using System.Collections.Immutable;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Claude;

internal static class ClaudeUsage
{
    public const string RequestId = "usage";
    public const string Request = $$$"""{"type":"control_request","request_id":"{{{RequestId}}}","request":{"subtype":"get_usage","skip_behaviors":true}}""" + "\n";

    private const string Week = "Week";

    public static bool TryRead(string output, out ImmutableArray<AgentMeter> meters)
    {
        ArgumentNullException.ThrowIfNull(output);

        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                using var document = JsonDocument.Parse(line);
                var envelope = AgentJson.Get(document.RootElement, "response"u8);

                if (AgentJson.GetString(envelope, "request_id"u8) == RequestId)
                {
                    return TryRead(AgentJson.Get(envelope, "response"u8), out meters);
                }
            }
            catch (JsonException)
            {
            }
        }

        meters = [];
        return false;
    }

    public static bool TryRead(JsonElement response, out ImmutableArray<AgentMeter> meters)
    {
        meters = [];
        var limits = AgentJson.Get(response, "rate_limits"u8);

        if (limits.ValueKind != JsonValueKind.Object)
        {
            return AgentJson.Get(response, "rate_limits_available"u8).ValueKind == JsonValueKind.False;
        }

        var found = ImmutableArray.CreateBuilder<AgentMeter>();
        Add(found, AgentJson.Get(limits, "five_hour"u8), "5 hours", string.Empty);
        Add(found, AgentJson.Get(limits, "seven_day"u8), Week, string.Empty);
        var shared = found.Count;

        foreach (var model in AgentJson.GetItems(limits, "model_scoped"u8))
        {
            Add(found, model, Week, AgentJson.GetString(model, "display_name"u8) ?? string.Empty);
        }

        if (found.Count == shared)
        {
            Add(found, AgentJson.Get(limits, "seven_day_opus"u8), Week, "Opus");
            Add(found, AgentJson.Get(limits, "seven_day_sonnet"u8), Week, "Sonnet");
        }

        meters = found.ToImmutable();
        return true;
    }

    private static void Add(ImmutableArray<AgentMeter>.Builder meters, JsonElement window, string name, string scope)
    {
        if (AgentJson.GetNumber(window, "utilization"u8) is { } used)
        {
            meters.Add(new AgentMeter(name, scope, used, AgentJson.GetTime(window, "resets_at"u8)));
        }
    }
}
