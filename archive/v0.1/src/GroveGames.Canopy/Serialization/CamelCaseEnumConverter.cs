using System.Text.Json;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Serialization;

/// <summary>
/// Writes enums as camelCase strings. AOT-safe: built on the generic
/// <see cref="JsonStringEnumConverter{TEnum}"/>, never the non-generic one.
/// </summary>
internal sealed class CamelCaseEnumConverter<TEnum> : JsonStringEnumConverter<TEnum>
    where TEnum : struct, Enum
{
    public CamelCaseEnumConverter()
        : base(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
    {
    }
}
