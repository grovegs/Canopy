using System.Runtime.InteropServices;

namespace GameViewSpike;

/// <summary>IOSurface and MTLSharedEvent, the two native objects Avalonia's Metal interop asks for.</summary>
internal static unsafe partial class Mac
{
    private const string Surface = "/System/Library/Frameworks/IOSurface.framework/IOSurface";
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    [LibraryImport("CanopyHost", EntryPoint = "CanopyHost_Listen")] public static partial int ListenForSurfaces();
    [LibraryImport("CanopyHost", EntryPoint = "CanopyHost_Receive")] private static partial int Receive(nint* surfaces);
    [LibraryImport(Surface)] private static partial int IOSurfaceLock(nint surface, uint options, uint* seed);
    [LibraryImport(Surface)] private static partial int IOSurfaceUnlock(nint surface, uint options, uint* seed);
    [LibraryImport(Surface)] private static partial byte* IOSurfaceGetBaseAddress(nint surface);
    [LibraryImport(Surface)] private static partial nuint IOSurfaceGetBytesPerRow(nint surface);
    [LibraryImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")] public static partial void CFRelease(nint o);
    [LibraryImport("/System/Library/Frameworks/Metal.framework/Metal")] private static partial nint MTLCreateSystemDefaultDevice();
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial nint sel_registerName(string name);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] private static partial nint Send(nint self, nint sel);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] private static partial ulong SendUInt64(nint self, nint sel);

    /// <summary>Takes the surfaces Unity sent over the Mach service, or null.</summary>
    public static nint[]? ReceiveSurfaces()
    {
        var surfaces = new nint[3];
        fixed (nint* p = surfaces)
        {
            return Receive(p) == 0 ? surfaces : null;
        }
    }

    public static nint CreateSharedEvent() => Send(MTLCreateSystemDefaultDevice(), sel_registerName("newSharedEvent"));

    public static ulong SignaledValue(nint sharedEvent) => SendUInt64(sharedEvent, sel_registerName("signaledValue"));

    /// <summary>Green channel of one pixel. Only for the latency probe.</summary>
    public static byte ReadGreen(nint surface, int x, int y)
    {
        const uint ReadOnly = 1;
        IOSurfaceLock(surface, ReadOnly, null);
        var value = IOSurfaceGetBaseAddress(surface)[(nuint)y * IOSurfaceGetBytesPerRow(surface) + (nuint)x * 4 + 1];
        IOSurfaceUnlock(surface, ReadOnly, null);
        return value;
    }
}
