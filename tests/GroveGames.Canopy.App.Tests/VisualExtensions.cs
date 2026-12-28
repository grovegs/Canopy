using Avalonia;
using Avalonia.LogicalTree;

namespace GroveGames.Canopy.App.Tests;

public static class VisualExtensions
{
    public static bool IsShown(this Visual visual)
    {
        return visual.GetSelfAndLogicalAncestors().OfType<Visual>().All(v => v.IsVisible);
    }
}
