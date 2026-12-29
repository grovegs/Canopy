using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace GroveGames.Canopy.Host.Video;

// BT.601 with 16 to 235, in steps of 1/64. Sums that are too large are cut, as the colors would be.
internal static unsafe class VideoColors
{
    private const short Light = 75;
    private const short RedFromV = 102;
    private const short GreenFromU = 25;
    private const short GreenFromV = 52;
    private const short BlueFromU = 129;
    private const short Half = 32;
    private const int Shift = 6;

    public static void ToBgra(byte* light, nint lightStride, byte* color, nint colorStride, byte* target, nint targetStride, int width, int height)
    {
        for (var y = 0; y < height; y++)
        {
            RowToBgra(light + y * lightStride, color + y / 2 * colorStride, target + y * targetStride, width);
        }
    }

    public static void Interleave(byte* u, byte* v, byte* target, int count)
    {
        var x = 0;

        for (; x <= count - Vector128<byte>.Count; x += Vector128<byte>.Count)
        {
            var first = Vector128.Load(u + x);
            var second = Vector128.Load(v + x);
            Vector128.Store((Vector128.WidenLower(first) | (Vector128.WidenLower(second) << 8)).AsByte(), target + x * 2);
            Vector128.Store((Vector128.WidenUpper(first) | (Vector128.WidenUpper(second) << 8)).AsByte(), target + x * 2 + Vector128<byte>.Count);
        }

        for (; x < count; x++)
        {
            target[x * 2] = u[x];
            target[x * 2 + 1] = v[x];
        }
    }

    // Every light value has its own pixel, and four pixels share their color. The size is even.
    public static void FromBgra(byte* source, nint sourceStride, byte* light, byte* u, byte* v, int width, int height)
    {
        for (var y = 0; y < height; y += 2)
        {
            var first = source + y * sourceStride;
            var second = first + sourceStride;
            LightFromBgra(first, light + (nint)y * width, width);
            LightFromBgra(second, light + (nint)(y + 1) * width, width);
            ColorFromBgra(first, second, u + (nint)(y / 2) * (width / 2), v + (nint)(y / 2) * (width / 2), width);
        }
    }

    private static void LightFromBgra(byte* source, byte* target, int width)
    {
        var x = 0;

        for (; x <= width - 8; x += 8)
        {
            var (blue, green, red) = Split(source + x * 4);
            var value = (((blue * 25) + (green * 129) + (red * 66) + Vector128.Create((ushort)128)) >>> 8) + Vector128.Create((ushort)16);
            Vector64.Store(Vector128.Narrow(value, value).GetLower(), target + x);
        }

        for (; x < width; x++)
        {
            var pixel = source + x * 4;
            target[x] = (byte)(((pixel[0] * 25 + pixel[1] * 129 + pixel[2] * 66 + 128) >> 8) + 16);
        }
    }

    private static void ColorFromBgra(byte* first, byte* second, byte* u, byte* v, int width)
    {
        var x = 0;

        for (; x <= width - 16; x += 16)
        {
            var (blue, green, red) = Average(first + x * 4, second + x * 4);
            var (nextBlue, nextGreen, nextRed) = Average(first + x * 4 + 32, second + x * 4 + 32);
            StoreColor(blue, green, red, u + x / 2, v + x / 2);
            StoreColor(nextBlue, nextGreen, nextRed, u + x / 2 + 4, v + x / 2 + 4);
        }

        for (; x < width; x += 2)
        {
            var a = first + x * 4;
            var b = second + x * 4;
            var blue = (a[0] + a[4] + b[0] + b[4] + 2) >> 2;
            var green = (a[1] + a[5] + b[1] + b[5] + 2) >> 2;
            var red = (a[2] + a[6] + b[2] + b[6] + 2) >> 2;
            u[x / 2] = (byte)(((blue * 112 - green * 74 - red * 38 + 128) >> 8) + 128);
            v[x / 2] = (byte)(((red * 112 - green * 94 - blue * 18 + 128) >> 8) + 128);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector128<ushort> Blue, Vector128<ushort> Green, Vector128<ushort> Red) Split(byte* source)
    {
        var first = Vector128.Load(source).AsUInt32();
        var second = Vector128.Load(source + 16).AsUInt32();
        var mask = Vector128.Create(0xFFu);
        return (Vector128.Narrow(first & mask, second & mask), Vector128.Narrow((first >>> 8) & mask, (second >>> 8) & mask), Vector128.Narrow((first >>> 16) & mask, (second >>> 16) & mask));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector128<int> Blue, Vector128<int> Green, Vector128<int> Red) Average(byte* first, byte* second)
    {
        var (blue, green, red) = Split(first);
        var (nextBlue, nextGreen, nextRed) = Split(second);
        return (Average(blue + nextBlue), Average(green + nextGreen), Average(red + nextRed));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Average(Vector128<ushort> sums)
    {
        var pairs = sums.AsUInt32();
        return (((pairs & Vector128.Create(0xFFFFu)) + (pairs >>> 16) + Vector128.Create(2u)) >>> 2).AsInt32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreColor(Vector128<int> blue, Vector128<int> green, Vector128<int> red, byte* u, byte* v)
    {
        var half = Vector128.Create(128);
        var first = ((blue * 112 - green * 74 - red * 38 + half) >> 8) + half;
        var second = ((red * 112 - green * 94 - blue * 18 + half) >> 8) + half;
        var bytes = Vector128.Narrow(Vector128.Narrow(first, second).AsUInt16(), Vector128<ushort>.Zero).AsUInt32();
        *(uint*)u = bytes.ToScalar();
        *(uint*)v = bytes.GetElement(1);
    }

    private static void RowToBgra(byte* light, byte* color, byte* target, int width)
    {
        var x = 0;

        for (; x <= width - Vector128<byte>.Count; x += Vector128<byte>.Count)
        {
            var y = Vector128.Load(light + x);
            var uv = Vector128.Load(color + x).AsUInt16();
            var u = (uv & Vector128.Create((ushort)0xFF)).AsInt16() - Vector128.Create((short)128);
            var v = (uv >>> 8).AsInt16() - Vector128.Create((short)128);
            var blue = u * BlueFromU;
            var green = -(u * GreenFromU + v * GreenFromV);
            var red = v * RedFromV;
            Store(Vector128.WidenLower(y).AsInt16(), Twice(blue, false), Twice(green, false), Twice(red, false), target + x * 4);
            Store(Vector128.WidenUpper(y).AsInt16(), Twice(blue, true), Twice(green, true), Twice(red, true), target + x * 4 + 32);
        }

        for (; x < width; x++)
        {
            var y = (light[x] - 16) * Light + Half;
            var u = color[x & ~1] - 128;
            var v = color[x | 1] - 128;
            target[x * 4] = Clamp(y + u * BlueFromU);
            target[x * 4 + 1] = Clamp(y - u * GreenFromU - v * GreenFromV);
            target[x * 4 + 2] = Clamp(y + v * RedFromV);
            target[x * 4 + 3] = 0xFF;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Twice(Vector128<short> values, bool isUpper)
    {
        return isUpper
            ? Vector128.Shuffle(values, Vector128.Create((short)4, 4, 5, 5, 6, 6, 7, 7))
            : Vector128.Shuffle(values, Vector128.Create((short)0, 0, 1, 1, 2, 2, 3, 3));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Store(Vector128<short> y, Vector128<short> blue, Vector128<short> green, Vector128<short> red, byte* target)
    {
        var light = (y - Vector128.Create((short)16)) * Light + Vector128.Create(Half);
        var b = Cut(Vector128.AddSaturate(light, blue));
        var g = Cut(Vector128.AddSaturate(light, green));
        var r = Cut(Vector128.AddSaturate(light, red));
        var bg = (b | (g << 8)).AsUInt16();
        var ra = (r.AsUInt16() | Vector128.Create((ushort)0xFF00));
        Vector128.Store((Vector128.WidenLower(bg) | (Vector128.WidenLower(ra) << 16)).AsByte(), target);
        Vector128.Store((Vector128.WidenUpper(bg) | (Vector128.WidenUpper(ra) << 16)).AsByte(), target + 16);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Cut(Vector128<short> value)
    {
        return Vector128.Min(Vector128.Max(value >> Shift, Vector128<short>.Zero), Vector128.Create((short)255));
    }

    private static byte Clamp(int value)
    {
        return (byte)Math.Clamp(value >> Shift, 0, 255);
    }
}
