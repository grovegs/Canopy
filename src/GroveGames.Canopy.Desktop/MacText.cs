using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GroveGames.Canopy.Desktop;

// macOS makes light text on a dark background about a fifth heavier than its font is.
[SupportedOSPlatform("macos")]
internal static partial class MacText
{
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CurrentApplication = "kCFPreferencesCurrentApplication";
    private const string FontSmoothing = "AppleFontSmoothing";
    private const uint Utf8 = 0x08000100;
    private const nint Int32Number = 3;

    // Has to run before the first text is drawn. It counts for Canopy only, and what the user has set stays.
    public static void UseTrueWeight()
    {
        var application = CFStringCreateWithCString(0, CurrentApplication, Utf8);
        var key = CFStringCreateWithCString(0, FontSmoothing, Utf8);
        var chosen = CFPreferencesCopyAppValue(key, application);

        if (chosen == 0)
        {
            var off = 0;
            chosen = CFNumberCreate(0, Int32Number, in off);
            CFPreferencesSetAppValue(key, chosen, application);
        }

        CFRelease(chosen);
        CFRelease(key);
        CFRelease(application);
    }

    [LibraryImport(CoreFoundation, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint CFStringCreateWithCString(nint allocator, string text, uint encoding);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFNumberCreate(nint allocator, nint type, in int value);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFPreferencesCopyAppValue(nint key, nint application);

    [LibraryImport(CoreFoundation)]
    private static partial void CFPreferencesSetAppValue(nint key, nint value, nint application);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint value);
}
