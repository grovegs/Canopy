using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Projects;

public sealed class OpenTabs
{
    private readonly ImmutableArray<string> _directories;
    private readonly ImmutableArray<string> _recent;
    private readonly int _selected;

    public static OpenTabs Empty => new([], [], 0);

    public ImmutableArray<string> Directories => _directories;
    public ImmutableArray<string> Recent => _recent;
    public int Selected => _selected;

    [JsonConstructor]
    public OpenTabs(ImmutableArray<string> directories, ImmutableArray<string> recent, int selected)
    {
        _directories = directories.IsDefault ? [] : directories;
        _recent = recent.IsDefault ? [] : recent;
        _selected = selected;
    }
}
