using SkiaSharp;

namespace GroveGames.Canopy.Host.Video;

internal static unsafe class JpegPicture
{
    private const int MinSide = 16;

    // The planes follow each other: light, U and V. An odd last row or column is left out.
    public static bool TryRead(ReadOnlySpan<byte> jpeg, ref byte[] pixels, ref byte[] picture, out int width, out int height)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentNullException.ThrowIfNull(picture);

        width = 0;
        height = 0;

        if (!JpegSize.TryRead(jpeg, out var fullWidth, out var fullHeight) || fullWidth < MinSide || fullHeight < MinSide)
        {
            return false;
        }

        var stride = fullWidth * RawPicture.PixelSize;
        width = fullWidth & ~1;
        height = fullHeight & ~1;

        if (pixels.Length < stride * fullHeight)
        {
            pixels = new byte[stride * fullHeight];
        }

        if (picture.Length < width * height * 3 / 2)
        {
            picture = new byte[width * height * 3 / 2];
        }

        fixed (byte* source = jpeg, target = pixels, light = picture)
        {
            using var data = SKData.Create((nint)source, jpeg.Length);
            using var codec = SKCodec.Create(data);

            if (codec is null || codec.GetPixels(new SKImageInfo(fullWidth, fullHeight, SKColorType.Bgra8888, SKAlphaType.Opaque), (nint)target, stride, SKCodecOptions.Default) != SKCodecResult.Success)
            {
                return false;
            }

            var color = light + width * height;
            VideoColors.FromBgra(target, stride, light, color, color + width * height / 4, width, height);
        }

        return true;
    }
}
