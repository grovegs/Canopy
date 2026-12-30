using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Xml;

namespace GroveGames.Canopy.Host.Agents.Acp;

internal static class AcpUsage
{
    public static ImmutableArray<AgentMeter> Read(JsonElement status)
    {
        var meters = ImmutableArray.CreateBuilder<AgentMeter>();

        foreach (var pool in AgentJson.GetItems(status, "pools"u8))
        {
            var scope = AgentJson.GetString(pool, "label"u8) ?? string.Empty;

            foreach (var meter in AgentJson.GetItems(pool, "meters"u8))
            {
                if (ReadUsed(meter) is { } used)
                {
                    meters.Add(new AgentMeter(ReadName(meter), scope, used, AgentJson.GetTime(meter, "resetsAt"u8)));
                }
            }
        }

        return meters.ToImmutable();
    }

    private static double? ReadUsed(JsonElement meter)
    {
        if (AgentJson.GetNumber(meter, "usedPercent"u8) is { } percent)
        {
            return percent;
        }

        return AgentJson.GetNumber(meter, "used"u8) is { } used && AgentJson.GetNumber(meter, "limit"u8) is > 0 and var limit ? used / limit * 100 : null;
    }

    private static string ReadName(JsonElement meter)
    {
        return NameWindow(AgentJson.GetString(meter, "window"u8)) ?? AgentJson.GetString(meter, "label"u8) ?? "Usage";
    }

    private static string? NameWindow(string? window)
    {
        if (string.IsNullOrEmpty(window))
        {
            return null;
        }

        if (window == "P1M")
        {
            return "Month";
        }

        try
        {
            var length = XmlConvert.ToTimeSpan(window);
            return length switch
            {
                { TotalDays: 7 } => "Week",
                { TotalDays: 1 } => "Day",
                { TotalDays: > 1 } when length.Ticks % TimeSpan.TicksPerDay == 0 => string.Create(CultureInfo.InvariantCulture, $"{length.Days} days"),
                { TotalHours: 1 } => "Hour",
                { TotalHours: > 1 } when length.Ticks % TimeSpan.TicksPerHour == 0 => string.Create(CultureInfo.InvariantCulture, $"{(int)length.TotalHours} hours"),
                { TotalMinutes: >= 1 } => string.Create(CultureInfo.InvariantCulture, $"{(int)length.TotalMinutes} minutes"),
                _ => null,
            };
        }
        catch (Exception exception) when (exception is FormatException or OverflowException)
        {
            return null;
        }
    }
}
