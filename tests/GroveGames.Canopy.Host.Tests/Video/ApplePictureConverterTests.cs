using System.Runtime.InteropServices;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

public sealed unsafe partial class ApplePictureConverterTests
{
    private const int Width = 1179;
    private const int Height = 2556;
    private const string Surface = "/System/Library/Frameworks/IOSurface.framework/IOSurface";
    private static readonly byte[][] s_colors = [[132, 112, 255], [96, 160, 232], [33, 36, 20], [90, 100, 60]];

    [LibraryImport(Surface)]
    private static partial nint IOSurfaceCreate(nint properties);

    [LibraryImport(Surface)]
    private static partial int IOSurfaceLock(nint surface, uint options, uint* seed);

    [LibraryImport(Surface)]
    private static partial int IOSurfaceUnlock(nint surface, uint options, uint* seed);

    [LibraryImport(Surface)]
    private static partial byte* IOSurfaceGetBaseAddress(nint surface);

    [LibraryImport(Surface)]
    private static partial nuint IOSurfaceGetBytesPerRow(nint surface);

    private static nint CreateTexture()
    {
        var properties = AppleMedia.CreateDictionary(
            [
                AppleMedia.GetConstant(Surface, "kIOSurfaceWidth"),
                AppleMedia.GetConstant(Surface, "kIOSurfaceHeight"),
                AppleMedia.GetConstant(Surface, "kIOSurfaceBytesPerElement"),
                AppleMedia.GetConstant(Surface, "kIOSurfacePixelFormat"),
            ],
            [AppleMedia.CreateNumber(Width), AppleMedia.CreateNumber(Height), AppleMedia.CreateNumber(4), AppleMedia.CreateNumber(ApplePictureDecoder.Bgra)]);
        var surface = IOSurfaceCreate(properties);
        AppleMedia.CFRelease(properties);
        _ = IOSurfaceLock(surface, 0, null);
        var pixels = IOSurfaceGetBaseAddress(surface);
        var stride = (int)IOSurfaceGetBytesPerRow(surface);

        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var pixel = new Span<byte>(pixels + y * stride + x * 4, 4);
                s_colors[x * s_colors.Length / Width].CopyTo(pixel);
                pixel[3] = 255;
            }
        }

        _ = IOSurfaceUnlock(surface, 0, null);
        return surface;
    }

    [Fact]
    public void Convert_TextureOfAGame_KeepsItsColorsAsVideo()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only a Mac has them.");
        var texture = CreateTexture();
        using var converter = new ApplePictureConverter(Width, Height);
        using var encoder = new AppleVideoEncoder(20_000_000, static () => { });
        var pictures = new FrameBuffer();
        using var decoder = new AppleVideoDecoder(pictures, static () => { });
        byte[] frame = [];
        byte[] picture = [];

        for (var i = 0; i < 3; i++)
        {
            var pixels = converter.Convert(texture);
            Assert.True(encoder.TrySubmit(pixels, i * 16));
            AppleMedia.CFRelease(pixels);
            encoder.Finish();
            Assert.True(encoder.TryTake(ref frame, out var length));
            Assert.True(decoder.TryDecode(frame.AsSpan(0, length)));
        }

        AppleMedia.CFRelease(texture);
        Assert.True(pictures.TryTake(ref picture, out _));
        Assert.True(RawPicture.TryRead(picture.AsSpan(0, RawPicture.GetLength(Width - 1, Height)), out var width, out var height));
        Assert.Equal((Width - 1, Height), (width, height));

        for (var i = 0; i < s_colors.Length; i++)
        {
            var pixel = picture.AsSpan(RawPicture.HeaderSize + (height / 2 * width + (i * 2 + 1) * width / 8) * RawPicture.PixelSize, 3).ToArray();
            Assert.True(pixel.Zip(s_colors[i]).All(static pair => Math.Abs(pair.First - pair.Second) <= 4), $"{string.Join(',', pixel)} instead of {string.Join(',', s_colors[i])}");
        }
    }

    [Fact]
    public void Convert_ManyTextures_AllocatesNothing()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only a Mac has them.");
        var texture = CreateTexture();
        using var converter = new ApplePictureConverter(Width, Height);
        AppleMedia.CFRelease(converter.Convert(texture));
        var allocated = long.MaxValue;

        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < 20; i++)
            {
                AppleMedia.CFRelease(converter.Convert(texture));
            }

            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, allocated);
        AppleMedia.CFRelease(texture);
    }
}
