using Avalonia;
using Avalonia.LogicalTree;

namespace GroveGames.Canopy.Desktop.Tests;

public static class VisualExtensions
{
    // IsEffectivelyVisible is true for a control inside a page that was hidden before its first layout.
    public static bool IsShown(this Visual visual)
    {
        return visual.GetSelfAndLogicalAncestors().OfType<Visual>().All(v => v.IsVisible);
    }
}
