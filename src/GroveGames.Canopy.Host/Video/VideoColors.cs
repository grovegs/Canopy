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
    private const short LightFromU = 25;
    private const short LightFromV = 49;
    private const short UFromU = -3;
    private const short UFromV = -28;
    private const short VFromU = -19;
    private const short VFromV = -4;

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

    public static void Split(byte* source, byte* u, byte* v, int count)
    {
        var x = 0;

        for (; x <= count - Vector128<byte>.Count; x += Vector128<byte>.Count)
        {
            var first = Vector128.Load(source + x * 2).AsUInt16();
            var second = Vector128.Load(source + x * 2 + Vector128<byte>.Count).AsUInt16();
            var mask = Vector128.Create((ushort)0xFF);
            Vector128.Store(Vector128.Narrow(first & mask, second & mask), u + x);
            Vector128.Store(Vector128.Narrow(first >>> 8, second >>> 8), v + x);
        }

        for (; x < count; x++)
        {
            u[x] = source[x * 2];
            v[x] = source[x * 2 + 1];
        }
    }

    // BT.709 weighs red, green and blue differently, so its light depends on the color here. Both are in steps of 1/256.
    public static void LightFromBt709(byte* light, byte* color, byte* target, int width)
    {
        var x = 0;

        for (; x <= width - Vector128<byte>.Count; x += Vector128<byte>.Count)
        {
            var y = Vector128.Load(light + x);
            var (u, v) = SplitColor(color + x);
            var change = (u * LightFromU + v * LightFromV + Vector128.Create((short)128)) >> 8;
            var lower = Vector128.WidenLower(y).AsInt16() + Twice(change, false);
            var upper = Vector128.WidenUpper(y).AsInt16() + Twice(change, true);
            Vector128.Store(Vector128.Narrow(CutToByte(lower).AsUInt16(), CutToByte(upper).AsUInt16()), target + x);
        }

        for (; x < width; x++)
        {
            target[x] = (byte)Math.Clamp(light[x] + (((color[x & ~1] - 128) * LightFromU + (color[x | 1] - 128) * LightFromV + 128) >> 8), 0, 255);
        }
    }

    public static void ColorFromBt709(byte* color, int count)
    {
        var x = 0;

        for (; x <= count - Vector128<ushort>.Count; x += Vector128<ushort>.Count)
        {
            var (u, v) = SplitColor(color + x * 2);
            var half = Vector128.Create((short)128);
            var newU = CutToByte(u + half + ((u * UFromU + v * UFromV + half) >> 8));
            var newV = CutToByte(v + half + ((u * VFromU + v * VFromV + half) >> 8));
            Vector128.Store((newU | (newV << 8)).AsByte(), color + x * 2);
        }

        for (; x < count; x++)
        {
            var u = color[x * 2] - 128;
            var v = color[x * 2 + 1] - 128;
            color[x * 2] = (byte)Math.Clamp(u + 128 + ((u * UFromU + v * UFromV + 128) >> 8), 0, 255);
            color[x * 2 + 1] = (byte)Math.Clamp(v + 128 + ((u * VFromU + v * VFromV + 128) >> 8), 0, 255);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector128<short> U, Vector128<short> V) SplitColor(byte* color)
    {
        var both = Vector128.Load(color).AsUInt16();
        var half = Vector128.Create((short)128);
        return ((both & Vector128.Create((ushort)0xFF)).AsInt16() - half, (both >>> 8).AsInt16() - half);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> CutToByte(Vector128<short> value)
    {
        return Vector128.Min(Vector128.Max(value, Vector128<short>.Zero), Vector128.Create((short)255));
    }

    private static void RowToBgra(byte* light, byte* color, byte* target, int width)
    {
        var x = 0;

        for (; x <= width - Vector128<byte>.Count; x += Vector128<byte>.Count)
        {
            var y = Vector128.Load(light + x);
            var (u, v) = SplitColor(color + x);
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
        return CutToByte(value >> Shift);
    }

    private static byte Clamp(int value)
    {
        return (byte)Math.Clamp(value >> Shift, 0, 255);
    }
}
