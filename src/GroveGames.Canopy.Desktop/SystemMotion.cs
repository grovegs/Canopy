using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GroveGames.Canopy.Desktop;

internal static partial class SystemMotion
{
    private const string ObjectiveC = "/usr/lib/libobjc.dylib";
    private const uint GetClientAreaAnimation = 0x1042;

    public static bool IsAllowed()
    {
        return OperatingSystem.IsMacOS() ? !IsReducedOnMac() : !OperatingSystem.IsWindows() || IsOnInWindows();
    }

    [SupportedOSPlatform("macos")]
    private static bool IsReducedOnMac()
    {
        var workspace = Send(GetClass("NSWorkspace"), GetSelector("sharedWorkspace"));
        return SendForByte(workspace, GetSelector("accessibilityDisplayShouldReduceMotion")) != 0;
    }

    [SupportedOSPlatform("windows")]
    private static bool IsOnInWindows()
    {
        return SystemParametersInfo(GetClientAreaAnimation, 0, out var isOn, 0) == 0 || isOn != 0;
    }

    [LibraryImport(ObjectiveC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint GetClass(string name);

    [LibraryImport(ObjectiveC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint GetSelector(string name);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial byte SendForByte(nint receiver, nint selector);

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static partial int SystemParametersInfo(uint action, uint parameter, out int value, uint flags);
}
