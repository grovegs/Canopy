using System.Diagnostics;
using System.Runtime.InteropServices;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Games;

public sealed unsafe partial class MacFrameEncoderTests
{
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string Surface = "/System/Library/Frameworks/IOSurface.framework/IOSurface";
    private const int Bgra = 0x42475241;

    [LibraryImport(Surface)]
    private static partial nint IOSurfaceCreate(nint properties);

    [LibraryImport(Surface)]
    private static partial int IOSurfaceLock(nint surface, uint options, uint* seed);

    [LibraryImport(Surface)]
    private static partial int IOSurfaceUnlock(nint surface, uint options, uint* seed);

    [LibraryImport(Surface)]
    private static partial byte* IOSurfaceGetBaseAddress(nint surface);

    [LibraryImport(Surface)]
    private static partial nuint IOSurfaceGetAllocSize(nint surface);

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
        using var converter = new ApplePictureConverter(1170, 2532);
        using var encoder = new MacFrameEncoder(1170, 2532);
        var picture = converter.Convert(surface);
        Assert.True(encoder.TryEncode(picture, out var frame));
        Assert.True(frame.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]));
        var watch = Stopwatch.StartNew();
        var allocated = long.MaxValue;

        // A collection that another test causes counts the unused rest of this thread's memory, so one clean round is enough.
        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < 20; i++)
            {
                encoder.TryEncode(picture, out _);
            }

            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"{watch.Elapsed.TotalMilliseconds / 60:0.0} ms a frame");
        Assert.Equal(0, allocated);
        CFRelease(picture);
        CFRelease(surface);
    }

    // Whoever opens a JPEG takes its colors for BT.601. From a texture of this size the system would write BT.709.
    [Fact]
    public void TryEncode_LargeSurface_KeepsItsColors()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Assert.Skip("Only a Mac has IOSurfaces.");
            return;
        }

        var surface = CreateSurface(1170, 2532);
        _ = IOSurfaceLock(surface, 0, null);
        new Span<uint>(IOSurfaceGetBaseAddress(surface), (int)IOSurfaceGetAllocSize(surface) / 4).Fill(0xFFFC768A);
        _ = IOSurfaceUnlock(surface, 0, null);
        using var converter = new ApplePictureConverter(1170, 2532);
        using var encoder = new MacFrameEncoder(1170, 2532);
        var picture = converter.Convert(surface);
        Assert.True(encoder.TryEncode(picture, out var frame));
        CFRelease(picture);
        CFRelease(surface);
        nint format;
        Assert.Equal(0, AppleMedia.CMVideoFormatDescriptionCreate(0, 0x6A706567, 1170, 2532, 0, &format));
        using var decoder = new ApplePictureDecoder(format, ApplePictureDecoder.VideoRange420);
        var pixels = decoder.Decode(frame);
        Assert.Equal(0, AppleMedia.CVPixelBufferLockBaseAddress(pixels, 1));

        var brightness = AppleMedia.CVPixelBufferGetBaseAddressOfPlane(pixels, 0)[0];

        _ = AppleMedia.CVPixelBufferUnlockBaseAddress(pixels, 1);
        Assert.InRange(brightness, 153, 155);
    }
}
