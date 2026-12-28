using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GroveGames.Canopy.Host.Processes;

[SupportedOSPlatform("macos")]
internal static partial class MacPrograms
{
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";
    private const string ObjectiveC = "/usr/lib/libobjc.dylib";

    public static bool Quit(int processId)
    {
        NativeLibrary.Load(AppKit);
        var program = SendInt(objc_getClass("NSRunningApplication"), sel_registerName("runningApplicationWithProcessIdentifier:"), processId);
        return program != 0 && SendBool(program, sel_registerName("terminate")) != 0;
    }

    [LibraryImport(ObjectiveC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(ObjectiveC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial nint SendInt(nint receiver, nint selector, int value);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial byte SendBool(nint receiver, nint selector);
}
