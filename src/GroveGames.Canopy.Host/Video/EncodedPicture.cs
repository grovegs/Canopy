namespace GroveGames.Canopy.Host.Video;

// Every maker writes the stream a little differently. Devices get one form: what is needed to begin, then the picture, with our colors and never out of order.
internal static class EncodedPicture
{
    private const int KeyPicture = 5;
    private const int MaxAdded = 32;
    private const int UnspecifiedFormat = 5;
    private const int Bt709 = 1;
    private const int Bt601 = 6;
    private const int LongestMove = 16;

    public static int Convert(ReadOnlySpan<byte> encoded, ReadOnlySpan<byte> header, ref byte[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        var isKeyPicture = false;
        var hasSequence = false;
        var needed = MaxAdded;

        for (var rest = encoded; TryReadPart(ref rest, out var part);)
        {
            isKeyPicture |= VideoStream.GetKind(part) == KeyPicture;
            hasSequence |= VideoStream.GetKind(part) == VideoStream.SequenceParameters;
            needed += VideoStream.StartCodeSize + part.Length + (VideoStream.GetKind(part) == VideoStream.SequenceParameters ? part.Length : 0);
        }

        needed += header.Length * 3;

        if (buffer.Length < needed)
        {
            buffer = new byte[needed * 2];
        }

        var used = 0;

        if (isKeyPicture && !hasSequence)
        {
            used = Append(header, buffer, used);
        }

        return Append(encoded, buffer, used);
    }

    private static int Append(ReadOnlySpan<byte> source, Span<byte> target, int used)
    {
        while (TryReadPart(ref source, out var part))
        {
            var kind = VideoStream.GetKind(part);

            if (kind is not (>= 1 and <= KeyPicture or VideoStream.SequenceParameters or VideoStream.PictureParameters))
            {
                continue;
            }

            target[used..(used + VideoStream.StartCodeSize)].Clear();
            target[used + VideoStream.StartCodeSize - 1] = 1;
            used += VideoStream.StartCodeSize;

            if (kind == VideoStream.SequenceParameters)
            {
                used += WriteSequence(part, target[used..]);
                continue;
            }

            part.CopyTo(target[used..]);
            used += part.Length;
        }

        return used;
    }

    private static int WriteSequence(ReadOnlySpan<byte> sequence, Span<byte> target)
    {
        if (!VideoSize.TryRead(sequence, out _, out _, out var references, out var bitCount))
        {
            sequence.CopyTo(target);
            return sequence.Length;
        }

        sequence[..VideoStream.StartCodeSize].CopyTo(target);
        var bits = new VideoBits(sequence[VideoStream.StartCodeSize..]);
        var writer = new VideoBitWriter(target[VideoStream.StartCodeSize..]);

        for (var i = 0; i < bitCount; i++)
        {
            writer.Write(bits.Read(1), 1);
        }

        writer.Write(0b1_0_0_1, 4);
        writer.Write(UnspecifiedFormat, 3);
        writer.Write(0b0_1, 2);
        writer.Write(Bt709, 8);
        writer.Write(Bt709, 8);
        writer.Write(Bt601, 8);
        writer.Write(0b0_0_0_0_0_1_1, 7);
        writer.WriteNumber(0);
        writer.WriteNumber(0);
        writer.WriteNumber(LongestMove);
        writer.WriteNumber(LongestMove);
        writer.WriteNumber(0);
        writer.WriteNumber(Math.Max(references, 1));
        return VideoStream.StartCodeSize + writer.Finish();
    }

    private static bool TryReadPart(ref ReadOnlySpan<byte> frame, out ReadOnlySpan<byte> part)
    {
        part = default;
        var start = frame.IndexOf((ReadOnlySpan<byte>)[0, 0, 1]);

        if (start < 0)
        {
            return false;
        }

        var rest = frame[(start + 3)..];
        var end = rest.IndexOf((ReadOnlySpan<byte>)[0, 0, 1]);
        part = (end < 0 ? rest : rest[..end]).TrimEnd((byte)0);
        frame = end < 0 ? default : rest[end..];
        return !part.IsEmpty;
    }
}
