using System.Collections.Immutable;
using System.Text.Json.Serialization;
using GroveGames.Canopy.Host.Agents;

namespace GroveGames.Canopy.Host.Projects;

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ImmutableArray<AgentSetting>))]
internal sealed partial class AgentSettingsContext : JsonSerializerContext;
