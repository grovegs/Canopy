using System.Runtime.Versioning;
using Android.Window;

namespace GroveGames.Canopy.Android;

[SupportedOSPlatform("android31.0")]
internal sealed class SplashRemover : Java.Lang.Object, ISplashScreenOnExitAnimationListener
{
    public void OnSplashScreenExit(SplashScreenView view)
    {
        view.Remove();
    }
}
