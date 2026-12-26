using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GroveGames.Canopy.Host.Games;

// Receives the game's IOSurfaces as Mach ports, so no other process can open them.
[SupportedOSPlatform("macos")]
public sealed unsafe partial class MacSurfacePort : ISurfacePort
{
    private const string System = "/usr/lib/libSystem.dylib";
    private const string Surface = "/System/Library/Frameworks/IOSurface.framework/IOSurface";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const int BootstrapPort = 4;
    private const int ReceiveMessage = 0x2;
    private const int ReceiveTimeout = 0x100;
    private const uint ComplexMessage = 0x80000000;
    private const byte SendRight = 17;
    private const int HeaderSize = 24;
    private const int BodySize = 4;
    private const int DescriptorSize = 12;
    private const int MessageSize = HeaderSize + BodySize + (GameLink.SlotCount * DescriptorSize);
    private const int BufferSize = 256;

    private readonly uint _port;
    private bool _disposed;

    public MacSurfacePort(string serviceName)
    {
        ArgumentException.ThrowIfNullOrEmpty(serviceName);

        uint bootstrap;
        var result = task_get_special_port(mach_task_self(), BootstrapPort, &bootstrap);

        if (result == 0)
        {
            fixed (uint* port = &_port)
            {
                result = bootstrap_check_in(bootstrap, serviceName, port);
            }
        }

        if (result != 0)
        {
            throw new InvalidOperationException($"The surface service is unavailable ({result}).");
        }
    }

    public bool TryReceive(TimeSpan timeout, out ImmutableArray<nint> handles)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        handles = [];
        var message = stackalloc byte[BufferSize];

        if (mach_msg(message, ReceiveMessage | ReceiveTimeout, 0, BufferSize, _port, (uint)timeout.TotalMilliseconds, 0) != 0)
        {
            return false;
        }

        if (!IsValid(message))
        {
            mach_msg_destroy(message);
            return false;
        }

        var surfaces = ImmutableArray.CreateBuilder<nint>(GameLink.SlotCount);
        var isComplete = true;

        for (var i = 0; i < GameLink.SlotCount; i++)
        {
            var port = *(uint*)GetDescriptor(message, i);
            var surface = IOSurfaceLookupFromMachPort(port);
            _ = mach_port_deallocate(mach_task_self(), port);
            surfaces.Add(surface);
            isComplete &= surface != 0;
        }

        if (!isComplete)
        {
            foreach (var surface in surfaces)
            {
                Release(surface);
            }

            return false;
        }

        handles = surfaces.MoveToImmutable();
        return true;
    }

    public void Retain(nint handle)
    {
        if (handle != 0)
        {
            _ = CFRetain(handle);
        }
    }

    public void Release(nint handle)
    {
        if (handle != 0)
        {
            CFRelease(handle);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ = mach_port_mod_refs(mach_task_self(), _port, 1, -1);
    }

    // Any program of this user can send to the service, so the layout is checked before a port is touched.
    private static bool IsValid(byte* message)
    {
        if ((*(uint*)message & ComplexMessage) == 0 || *(uint*)(message + 4) != MessageSize || *(uint*)(message + HeaderSize) != GameLink.SlotCount)
        {
            return false;
        }

        for (var i = 0; i < GameLink.SlotCount; i++)
        {
            var descriptor = GetDescriptor(message, i);

            if (descriptor[10] != SendRight || descriptor[11] != 0)
            {
                return false;
            }
        }

        return true;
    }

    private static byte* GetDescriptor(byte* message, int index)
    {
        return message + HeaderSize + BodySize + (index * DescriptorSize);
    }

    [LibraryImport(System)]
    private static partial uint mach_task_self();

    [LibraryImport(System)]
    private static partial int task_get_special_port(uint task, int which, uint* port);

    [LibraryImport(System, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int bootstrap_check_in(uint bootstrap, string name, uint* port);

    [LibraryImport(System)]
    private static partial int mach_msg(byte* message, int option, uint sendSize, uint receiveSize, uint receiveName, uint timeout, uint notify);

    [LibraryImport(System)]
    private static partial void mach_msg_destroy(byte* message);

    [LibraryImport(System)]
    private static partial int mach_port_deallocate(uint task, uint name);

    [LibraryImport(System)]
    private static partial int mach_port_mod_refs(uint task, uint name, uint right, int delta);

    [LibraryImport(Surface)]
    private static partial nint IOSurfaceLookupFromMachPort(uint port);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFRetain(nint handle);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint handle);
}
