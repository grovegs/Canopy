using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Projects;

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(OpenTabs))]
internal sealed partial class OpenTabsContext : JsonSerializerContext;
