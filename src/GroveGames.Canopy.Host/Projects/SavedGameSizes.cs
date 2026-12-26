using System.Collections.Immutable;
using System.Text.Json.Serialization;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Projects;

internal sealed class SavedGameSizes
{
    private readonly ImmutableArray<GameSize> _sizes;
    private readonly ImmutableDictionary<string, GameSize> _chosen;

    public ImmutableArray<GameSize> Sizes => _sizes;

    // By the key of the project.
    public ImmutableDictionary<string, GameSize> Chosen => _chosen;

    [JsonConstructor]
    public SavedGameSizes(ImmutableArray<GameSize> sizes, ImmutableDictionary<string, GameSize>? chosen)
    {
        _sizes = sizes.IsDefault ? [] : sizes;
        _chosen = chosen ?? ImmutableDictionary<string, GameSize>.Empty;
    }
}
