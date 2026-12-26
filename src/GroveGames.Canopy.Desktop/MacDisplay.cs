using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GroveGames.Canopy.Desktop;

[SupportedOSPlatform("macos")]
internal static partial class MacDisplay
{
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private static readonly TimeSpan s_interval = TimeSpan.FromSeconds(1);

    // Avalonia needs a display that is on when it starts, and crashes without one. Later it does not mind.
    public static void WaitUntilOn()
    {
        if (IsOn())
        {
            return;
        }

        // Someone just started the app, so the display may wake up. With the lid closed there is none to wake.
        using var process = Process.Start(new ProcessStartInfo("/usr/bin/caffeinate", ["-u", "-t", "1"]));

        while (!IsOn())
        {
            Thread.Sleep(s_interval);
        }
    }

    private static bool IsOn()
    {
        return CGGetActiveDisplayList(0, 0, out var count) == 0 && count > 0;
    }

    [LibraryImport(CoreGraphics)]
    private static partial int CGGetActiveDisplayList(uint maxDisplays, nint displays, out uint count);
}
