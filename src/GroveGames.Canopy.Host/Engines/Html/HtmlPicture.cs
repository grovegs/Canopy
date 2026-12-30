using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Engines.Html;

// What a browser copies out of a frame: the light, then U and V one after the other (I420) or taking turns (NV12), without gaps.
internal static unsafe class HtmlPicture
{
    public const int MaxSide = 8192;

    public static int GetLength(int width, int height)
    {
        return width * height + (width + 1) / 2 * ((height + 1) / 2) * 2;
    }

    public static int Convert(ReadOnlySpan<byte> source, int width, int height, bool isPlanar, bool isBt709, ref byte[] target)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNotEqual(source.Length, GetLength(width, height));

        var columns = (width + 1) / 2;
        var stride = columns * 2;
        var length = Nv12Picture.GetLength(height, stride);

        if (target.Length < length)
        {
            target = new byte[length];
        }

        Nv12Picture.WriteHeader(target, width, height, stride);

        fixed (byte* light = source, picture = &target[Nv12Picture.HeaderSize])
        {
            var colors = light + width * height;
            var secondPlane = colors + columns * ((height + 1) / 2);

            for (var y = 0; y < height; y += 2)
            {
                var color = picture + (height + y / 2) * stride;

                if (isPlanar)
                {
                    VideoColors.Interleave(colors + y / 2 * columns, secondPlane + y / 2 * columns, color, columns);
                }
                else
                {
                    Copy(colors + y / 2 * stride, color, stride);
                }

                for (var row = y; row < Math.Min(y + 2, height); row++)
                {
                    if (isBt709)
                    {
                        VideoColors.LightFromBt709(light + row * width, color, picture + row * stride, width);
                    }
                    else
                    {
                        Copy(light + row * width, picture + row * stride, width);
                    }
                }

                if (isBt709)
                {
                    VideoColors.ColorFromBt709(color, columns);
                }
            }
        }

        return length;
    }

    private static void Copy(byte* source, byte* target, int length)
    {
        new ReadOnlySpan<byte>(source, length).CopyTo(new Span<byte>(target, length));
    }
}
