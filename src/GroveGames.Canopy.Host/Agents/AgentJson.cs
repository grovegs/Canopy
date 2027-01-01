using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents;

internal static class AgentJson
{
    public static string? GetString(JsonElement element, ReadOnlySpan<byte> name)
    {
        return Get(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
    }

    public static JsonElement Get(JsonElement element, ReadOnlySpan<byte> name)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;
    }

    public static double? GetNumber(JsonElement element, ReadOnlySpan<byte> name)
    {
        return Get(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetDouble(out var number) ? number : null;
    }

    public static DateTimeOffset? GetTime(JsonElement element, ReadOnlySpan<byte> name)
    {
        return Get(element, name) is { ValueKind: JsonValueKind.String } value && value.TryGetDateTimeOffset(out var time) ? time : null;
    }

    public static bool Has(JsonElement element, ReadOnlySpan<byte> name)
    {
        return Get(element, name).ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.False);
    }

    public static JsonElement.ArrayEnumerator GetItems(JsonElement element, ReadOnlySpan<byte> name)
    {
        return Get(element, name) is { ValueKind: JsonValueKind.Array } value ? value.EnumerateArray() : default;
    }
}
