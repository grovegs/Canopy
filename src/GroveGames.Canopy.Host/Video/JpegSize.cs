using System.Buffers.Binary;

namespace GroveGames.Canopy.Host.Video;

internal static class JpegSize
{
    public static bool TryRead(ReadOnlySpan<byte> jpeg, out int width, out int height)
    {
        width = 0;
        height = 0;

        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
        {
            return false;
        }

        var rest = jpeg[2..];

        while (rest.Length >= 9 && rest[0] == 0xFF)
        {
            var marker = rest[1];

            // The frame headers are C0 to CF, without three that mean something else.
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                height = BinaryPrimitives.ReadUInt16BigEndian(rest[5..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(rest[7..]);
                return width > 0 && height > 0;
            }

            var next = 2 + BinaryPrimitives.ReadUInt16BigEndian(rest[2..]);

            if (next >= rest.Length)
            {
                return false;
            }

            rest = rest[next..];
        }

        return false;
    }
}
