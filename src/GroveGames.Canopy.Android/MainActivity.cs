using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Avalonia.Android;

namespace GroveGames.Canopy.Android;

[Activity(
    Theme = "@style/Canopy",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.UiMode | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "canopy")]
public sealed class MainActivity : AvaloniaMainActivity
{
    private View? _cover;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            SplashScreen.SetOnExitAnimationListener(new SplashRemover());
        }

        if (Avalonia.Application.Current is CanopyApplication application && Window?.DecorView is ViewGroup window)
        {
            _cover = new View(this);
            _cover.SetBackgroundResource(Resource.Drawable.launch);
            window.AddView(_cover, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
            application.Drawn += Uncover;
        }
    }

    protected override void OnDestroy()
    {
        Uncover();
        base.OnDestroy();
    }

    private void Uncover()
    {
        if (_cover is not { } cover)
        {
            return;
        }

        _cover = null;
        ((CanopyApplication)Avalonia.Application.Current!).Drawn -= Uncover;
        (cover.Parent as ViewGroup)?.RemoveView(cover);
    }
}
