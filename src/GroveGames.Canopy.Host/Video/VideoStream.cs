namespace GroveGames.Canopy.Host.Video;

internal static class VideoStream
{
    public const int StartCodeSize = 4;
    public const int SequenceParameters = 7;
    public const int PictureParameters = 8;

    public static bool IsStart(ReadOnlySpan<byte> frame)
    {
        return frame.Length > StartCodeSize && GetKind(frame[StartCodeSize..]) == SequenceParameters;
    }

    public static int GetKind(ReadOnlySpan<byte> part)
    {
        return part[0] & 0x1F;
    }

    // Parts are separated by 0 0 0 1, which never appears inside one.
    public static bool TryReadPart(ref ReadOnlySpan<byte> frame, out ReadOnlySpan<byte> part)
    {
        part = default;

        if (frame.Length <= StartCodeSize || !frame.StartsWith((ReadOnlySpan<byte>)[0, 0, 0, 1]))
        {
            return false;
        }

        var rest = frame[StartCodeSize..];
        var end = rest.IndexOf((ReadOnlySpan<byte>)[0, 0, 0, 1]);
        part = end < 0 ? rest : rest[..end];
        frame = end < 0 ? default : rest[end..];
        return !part.IsEmpty;
    }
}
