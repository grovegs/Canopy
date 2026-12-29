namespace GroveGames.Canopy.Host.Video;

internal static class VideoSize
{
    private const int MaxSide = 16384;

    public static bool TryRead(ReadOnlySpan<byte> sequence, out int width, out int height)
    {
        return TryRead(sequence, out width, out height, out _, out _);
    }

    // The bits are counted after the first four bytes, up to what is said about colors and order.
    public static bool TryRead(ReadOnlySpan<byte> sequence, out int width, out int height, out int references, out int bitCount)
    {
        references = 0;
        bitCount = 0;
        width = 0;
        height = 0;

        if (sequence.Length < 4 || VideoStream.GetKind(sequence) != VideoStream.SequenceParameters)
        {
            return false;
        }

        var bits = new VideoBits(sequence[4..]);
        var chroma = 1;
        bits.ReadNumber();

        if (sequence[1] is 100 or 110 or 122 or 244 or 44 or 83 or 86 or 118 or 128)
        {
            chroma = bits.ReadNumber();
            SkipHighProfile(ref bits, chroma);
        }

        bits.ReadNumber();
        SkipOrder(ref bits);
        references = bits.ReadNumber();
        bits.Read(1);
        var columns = bits.ReadNumber() + 1;
        var rows = bits.ReadNumber() + 1;
        var fields = 2 - bits.Read(1);

        if (fields == 2)
        {
            bits.Read(1);
        }

        bits.Read(1);
        var (left, right, top, bottom) = bits.Read(1) == 1 ? (bits.ReadNumber(), bits.ReadNumber(), bits.ReadNumber(), bits.ReadNumber()) : default;
        bitCount = bits.Count;

        if (bits.IsBroken || columns > MaxSide / 16 || rows > MaxSide / 16)
        {
            return false;
        }

        var unitX = chroma is 1 or 2 ? 2 : 1;
        var unitY = (chroma == 1 ? 2 : 1) * fields;
        width = columns * 16 - (left + right) * unitX;
        height = rows * 16 * fields - (top + bottom) * unitY;
        return width > 0 && height > 0;
    }

    private static void SkipHighProfile(ref VideoBits bits, int chroma)
    {
        if (chroma == 3)
        {
            bits.Read(1);
        }

        bits.ReadNumber();
        bits.ReadNumber();
        bits.Read(1);

        if (bits.Read(1) == 0)
        {
            return;
        }

        for (var i = 0; i < (chroma == 3 ? 12 : 8); i++)
        {
            if (bits.Read(1) == 1)
            {
                SkipScaling(ref bits, i < 6 ? 16 : 64);
            }
        }
    }

    private static void SkipScaling(ref VideoBits bits, int size)
    {
        var last = 8;
        var next = 8;

        for (var i = 0; i < size && !bits.IsBroken; i++)
        {
            if (next != 0)
            {
                next = (last + bits.ReadSigned() + 256) % 256;
            }

            last = next == 0 ? last : next;
        }
    }

    private static void SkipOrder(ref VideoBits bits)
    {
        var kind = bits.ReadNumber();

        if (kind == 0)
        {
            bits.ReadNumber();
        }
        else if (kind == 1)
        {
            bits.Read(1);
            bits.ReadSigned();
            bits.ReadSigned();
            var count = bits.ReadNumber();

            for (var i = 0; i < count && !bits.IsBroken; i++)
            {
                bits.ReadSigned();
            }
        }
    }
}
