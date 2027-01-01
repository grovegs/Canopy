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

    public static void FromBgra(byte* source, nint sourceStride, byte* light, nint lightStride, byte* color, nint colorStride, int width, int height)
    {
        for (var y = 0; y < height; y++)
        {
            LightFromBgra(source + y * sourceStride, light + y * lightStride, width);
        }

        for (var y = 0; y < height; y += 2)
        {
            var row = source + y * sourceStride;
            ColorFromBgra(row, y + 1 < height ? row + sourceStride : row, color + y / 2 * colorStride, width);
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

    private static void LightFromBgra(byte* source, byte* target, int width)
    {
        var x = 0;

        for (; x <= width - Vector128<byte>.Count; x += Vector128<byte>.Count)
        {
            var lower = Vector128.Narrow(GetLight(source + x * 4), GetLight(source + x * 4 + 16));
            var upper = Vector128.Narrow(GetLight(source + x * 4 + 32), GetLight(source + x * 4 + 48));
            Vector128.Store(Vector128.Narrow(lower, upper), target + x);
        }

        for (; x < width; x++)
        {
            target[x] = (byte)((source[x * 4] * 25 + source[x * 4 + 1] * 129 + source[x * 4 + 2] * 66 + 128 >> 8) + 16);
        }
    }

    private static void ColorFromBgra(byte* first, byte* second, byte* target, int width)
    {
        var x = 0;

        for (; x <= width - Vector128<byte>.Count; x += Vector128<byte>.Count)
        {
            var lower = GetColor(first + x * 4, second + x * 4);
            var upper = GetColor(first + x * 4 + 32, second + x * 4 + 32);
            Vector128.Store(Vector128.Narrow(lower, upper), target + x);
        }

        for (; x < width; x += 2)
        {
            var next = Math.Min(x + 1, width - 1);
            var blue = Average(first, second, x, next, 0);
            var green = Average(first, second, x, next, 1);
            var red = Average(first, second, x, next, 2);
            target[x] = (byte)((blue * 112 - green * 74 - red * 38 + 128 >> 8) + 128);
            target[x + 1] = (byte)((red * 112 - green * 94 - blue * 18 + 128 >> 8) + 128);
        }
    }

    private static int Average(byte* first, byte* second, int x, int next, int channel)
    {
        return first[x * 4 + channel] + first[next * 4 + channel] + second[x * 4 + channel] + second[next * 4 + channel] + 2 >> 2;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> GetLight(byte* source)
    {
        var pixels = Vector128.Load(source).AsUInt16();
        var blueRed = ((pixels & Vector128.Create((ushort)0xFF)) * Vector128.Create(66u << 16 | 25u).AsUInt16()).AsUInt32();
        var green = ((pixels >>> 8) * Vector128.Create(129u).AsUInt16()).AsUInt32();
        var sum = (blueRed & Vector128.Create(0xFFFFu)) + (blueRed >>> 16) + green;
        return ((sum + Vector128.Create(128u)) >>> 8) + Vector128.Create(16u);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> GetColor(byte* first, byte* second)
    {
        var blueRed = AverageOfFour(first, second, 0);
        var green = AverageOfFour(first, second, 8).AsInt32();
        var blue = (blueRed & Vector128.Create(0xFFFFu)).AsInt32();
        var red = (blueRed >>> 16).AsInt32();
        var half = Vector128.Create(128);
        var u = ((blue * 112 - green * 74 - red * 38 + half) >> 8) + half;
        var v = ((red * 112 - green * 94 - blue * 18 + half) >> 8) + half;
        return (u | (v << 16)).AsUInt16();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> AverageOfFour(byte* first, byte* second, int shift)
    {
        var mask = Vector128.Create(shift == 0 ? 0x00FF00FFu : 0x000000FFu);
        var left = AddNeighbours(((Vector128.Load(first).AsUInt32() >>> shift) & mask) + ((Vector128.Load(second).AsUInt32() >>> shift) & mask));
        var right = AddNeighbours(((Vector128.Load(first + 16).AsUInt32() >>> shift) & mask) + ((Vector128.Load(second + 16).AsUInt32() >>> shift) & mask));
        return ((Vector128.Narrow(left, right).AsUInt16() + Vector128.Create((ushort)2)) >>> 2).AsUInt32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ulong> AddNeighbours(Vector128<uint> values)
    {
        return (values.AsUInt64() & Vector128.Create(0xFFFFFFFFul)) + (values.AsUInt64() >>> 32);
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
