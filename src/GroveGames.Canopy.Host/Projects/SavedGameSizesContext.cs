using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Projects;

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SavedGameSizes))]
internal sealed partial class SavedGameSizesContext : JsonSerializerContext;
