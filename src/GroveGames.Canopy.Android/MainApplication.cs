using Android.App;
using Android.Runtime;
using Avalonia.Android;

namespace GroveGames.Canopy.Android;

[Application]
public sealed class MainApplication : AvaloniaAndroidApplication<CanopyApplication>
{
    public MainApplication(nint handle, JniHandleOwnership ownership) : base(handle, ownership)
    {
    }
}
