using Android.App;
using Android.Content;
using Android.Content.PM;
using Avalonia.Android;

namespace GroveGames.Canopy.Android;

[Activity(
    Label = "Canopy",
    Theme = "@style/Canopy",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.UiMode | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "canopy")]
public sealed class MainActivity : AvaloniaMainActivity
{
}
