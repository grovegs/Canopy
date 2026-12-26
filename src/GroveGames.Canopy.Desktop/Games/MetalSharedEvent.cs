using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GroveGames.Canopy.Desktop.Games;

// The timeline semaphore Avalonia's Metal interop asks for.
[SupportedOSPlatform("macos")]
internal sealed partial class MetalSharedEvent : IDisposable
{
    private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";
    private const string Metal = "/System/Library/Frameworks/Metal.framework/Metal";

    private readonly nint _handle;
    private readonly nint _signaledValue;
    private bool _disposed;

    public nint Handle => _handle;

    public ulong SignaledValue
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            return SendUInt64(_handle, _signaledValue);
        }
    }

    public MetalSharedEvent()
    {
        var device = MTLCreateSystemDefaultDevice();

        if (device == 0)
        {
            throw new PlatformNotSupportedException("This computer has no Metal device.");
        }

        _handle = Send(device, sel_registerName("newSharedEvent"));
        _signaledValue = sel_registerName("signaledValue");
        _ = Send(device, sel_registerName("release"));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ = Send(_handle, sel_registerName("release"));
    }

    [LibraryImport(Metal)]
    private static partial nint MTLCreateSystemDefaultDevice();

    [LibraryImport(ObjectiveC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint target, nint selector);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial ulong SendUInt64(nint target, nint selector);
}
