using System.Buffers.Binary;

namespace GroveGames.Canopy.Host.Video;

public static unsafe class Nv12Picture
{
    public const int HeaderSize = 16;

    private const uint Mark = 0x3231564E;
    private const int MaxSide = 16384;

    public static int GetLength(int height, int stride)
    {
        return HeaderSize + checked(stride * (height + (height + 1) / 2));
    }

    public static void WriteHeader(Span<byte> target, int width, int height, int stride)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(target, Mark);
        BinaryPrimitives.WriteInt32LittleEndian(target[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(target[8..], height);
        BinaryPrimitives.WriteInt32LittleEndian(target[12..], stride);
    }

    public static bool TryRead(ReadOnlySpan<byte> frame, out int width, out int height, out int stride)
    {
        width = 0;
        height = 0;
        stride = 0;

        if (frame.Length < HeaderSize || BinaryPrimitives.ReadUInt32LittleEndian(frame) != Mark)
        {
            return false;
        }

        width = BinaryPrimitives.ReadInt32LittleEndian(frame[4..]);
        height = BinaryPrimitives.ReadInt32LittleEndian(frame[8..]);
        stride = BinaryPrimitives.ReadInt32LittleEndian(frame[12..]);
        return width is > 0 and <= MaxSide && height is > 0 and <= MaxSide && stride >= width && stride <= MaxSide * 2 && stride % 2 == 0 && frame.Length == GetLength(height, stride);
    }

    public static int FromBgra(ReadOnlySpan<byte> source, int width, int height, ref byte[] target)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNotEqual(source.Length, width * height * RawPicture.PixelSize);

        var stride = (width + 1) / 2 * 2;
        var length = GetLength(height, stride);

        if (target.Length < length)
        {
            target = new byte[length];
        }

        WriteHeader(target, width, height, stride);

        fixed (byte* pixels = source, light = &target[HeaderSize])
        {
            VideoColors.FromBgra(pixels, width * RawPicture.PixelSize, light, stride, light + (nint)height * stride, stride, width, height);
        }

        return length;
    }

    public static bool TryShow(ReadOnlySpan<byte> frame, nint target, int targetStride)
    {
        if (!TryRead(frame, out var width, out var height, out var stride))
        {
            return false;
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(targetStride, width * RawPicture.PixelSize);

        fixed (byte* light = frame[HeaderSize..])
        {
            VideoColors.ToBgra(light, stride, light + (nint)height * stride, stride, (byte*)target, targetStride, width, height);
        }

        return true;
    }
}
