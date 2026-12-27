using Android.OS;
using GroveGames.Canopy.App.Mobile;

namespace GroveGames.Canopy.Android;

public sealed class CanopyApplication : MobileApplication
{
    public CanopyApplication() : base(Build.Model ?? "Android")
    {
    }
}
