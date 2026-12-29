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
