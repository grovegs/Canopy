using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents;

// Reads what a CLI wrote, which can be missing or of another kind in the next version.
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

    public static bool Has(JsonElement element, ReadOnlySpan<byte> name)
    {
        return Get(element, name).ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.False);
    }

    public static JsonElement.ArrayEnumerator GetItems(JsonElement element, ReadOnlySpan<byte> name)
    {
        return Get(element, name) is { ValueKind: JsonValueKind.Array } value ? value.EnumerateArray() : default;
    }
}
