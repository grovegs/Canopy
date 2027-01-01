using GroveGames.Canopy.App.Mobile;
using UIKit;

namespace GroveGames.Canopy.iOS;

public sealed class CanopyApplication : MobileApplication
{
    public CanopyApplication() : base(UIDevice.CurrentDevice.Name)
    {
    }

    protected override bool AllowsMotion()
    {
        return !UIAccessibility.IsReduceMotionEnabled;
    }
}
