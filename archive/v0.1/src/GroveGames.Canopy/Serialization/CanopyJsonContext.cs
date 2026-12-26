using System.Text.Json.Serialization;
using GroveGames.Canopy.Agents;
using GroveGames.Canopy.Commands;
using GroveGames.Canopy.Engines;
using GroveGames.Canopy.Events;
using Microsoft.Extensions.Logging;

namespace GroveGames.Canopy.Serialization;

/// <summary>
/// Source-generated serialization for the wire protocol: camelCase properties, camelCase enum
/// strings, and a <c>type</c> discriminator that may appear anywhere in incoming objects.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    AllowOutOfOrderMetadataProperties = true,
    Converters =
    [
        typeof(CamelCaseEnumConverter<AgentState>),
        typeof(CamelCaseEnumConverter<EngineState>),
        typeof(CamelCaseEnumConverter<LogLevel>),
    ])]
[JsonSerializable(typeof(EventEnvelope))]
[JsonSerializable(typeof(CanopyEvent))]
[JsonSerializable(typeof(ClientCommand))]
public sealed partial class CanopyJsonContext : JsonSerializerContext;
