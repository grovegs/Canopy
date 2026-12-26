using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Desktop.Workspaces;

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SavedPaneLayout))]
internal sealed partial class PaneLayoutContext : JsonSerializerContext;
