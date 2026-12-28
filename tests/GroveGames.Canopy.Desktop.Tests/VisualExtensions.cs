using Avalonia;
using Avalonia.LogicalTree;

namespace GroveGames.Canopy.Desktop.Tests;

public static class VisualExtensions
{
    public static bool IsShown(this Visual visual)
    {
        return visual.GetSelfAndLogicalAncestors().OfType<Visual>().All(v => v.IsVisible);
    }
}
