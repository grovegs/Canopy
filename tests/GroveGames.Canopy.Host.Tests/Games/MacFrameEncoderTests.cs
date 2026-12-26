using System.Diagnostics;
using System.Runtime.InteropServices;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Tests.Games;

public sealed unsafe partial class MacFrameEncoderTests
{
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string Surface = "/System/Library/Frameworks/IOSurface.framework/IOSurface";
    private const int Bgra = 0x42475241;

    [LibraryImport(Surface)]
    private static partial nint IOSurfaceCreate(nint properties);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFNumberCreate(nint allocator, nint type, int* value);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFDictionaryCreate(nint allocator, nint* keys, nint* values, nint count, nint keyCallbacks, nint valueCallbacks);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint handle);

    private static nint CreateSurface(int width, int height)
    {
        var library = NativeLibrary.Load(Surface);
        var foundation = NativeLibrary.Load(CoreFoundation);
        string[] names = ["kIOSurfaceWidth", "kIOSurfaceHeight", "kIOSurfaceBytesPerElement", "kIOSurfacePixelFormat"];
        int[] numbers = [width, height, 4, Bgra];
        var keys = stackalloc nint[names.Length];
        var values = stackalloc nint[names.Length];

        for (var i = 0; i < names.Length; i++)
        {
            var number = numbers[i];
            keys[i] = *(nint*)NativeLibrary.GetExport(library, names[i]);
            values[i] = CFNumberCreate(0, 3, &number);
        }

        var properties = CFDictionaryCreate(0, keys, values, names.Length, NativeLibrary.GetExport(foundation, "kCFTypeDictionaryKeyCallBacks"), NativeLibrary.GetExport(foundation, "kCFTypeDictionaryValueCallBacks"));
        var surface = IOSurfaceCreate(properties);
        CFRelease(properties);
        return surface;
    }

    [Fact]
    public void TryEncode_Surface_IsAJpegWithoutAllocatingEachTime()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Assert.Skip("Only a Mac has IOSurfaces.");
            return;
        }

        var surface = CreateSurface(1170, 2532);
        using var encoder = new MacFrameEncoder(1170, 2532);
        Assert.True(encoder.TryEncode(surface, out var frame));
        Assert.True(frame.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]));
        var watch = Stopwatch.StartNew();
        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < 60; i++)
        {
            encoder.TryEncode(surface, out _);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        TestContext.Current.TestOutputHelper?.WriteLine($"{watch.Elapsed.TotalMilliseconds / 60:0.0} ms a frame");
        Assert.Equal(0, allocated);
        CFRelease(surface);
    }
}
