using System.Buffers.Binary;

namespace GroveGames.Canopy.Host.Video;

public static class RawPicture
{
    public const int HeaderSize = 12;
    public const int PixelSize = 4;

    private const uint Mark = 0x57415242;

    public static int GetLength(int width, int height)
    {
        return HeaderSize + checked(width * height * PixelSize);
    }

    public static void WriteHeader(Span<byte> target, int width, int height)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(target, Mark);
        BinaryPrimitives.WriteInt32LittleEndian(target[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(target[8..], height);
    }

    public static bool TryRead(ReadOnlySpan<byte> frame, out int width, out int height)
    {
        width = 0;
        height = 0;

        if (frame.Length < HeaderSize || BinaryPrimitives.ReadUInt32LittleEndian(frame) != Mark)
        {
            return false;
        }

        width = BinaryPrimitives.ReadInt32LittleEndian(frame[4..]);
        height = BinaryPrimitives.ReadInt32LittleEndian(frame[8..]);
        return width > 0 && height > 0 && frame.Length == GetLength(width, height);
    }
}
