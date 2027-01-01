using Android.Animation;
using Android.OS;
using GroveGames.Canopy.App.Mobile;

namespace GroveGames.Canopy.Android;

public sealed class CanopyApplication : MobileApplication
{
    public CanopyApplication() : base(Build.Model ?? "Android")
    {
    }

    protected override bool AllowsMotion()
    {
        return !OperatingSystem.IsAndroidVersionAtLeast(26) || ValueAnimator.AreAnimatorsEnabled();
    }
}
