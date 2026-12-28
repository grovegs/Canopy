using System.Buffers.Binary;
using static GroveGames.Canopy.Host.Video.AppleMedia;

namespace GroveGames.Canopy.Host.Video;

// Turns H.264 back into pixels with the media hardware.
internal sealed unsafe class AppleVideoDecoder : IDisposable
{
    private const int StartCodeSize = 4;
    private const int SequenceParameters = 7;
    private const int PictureParameters = 8;
    private const ulong ReadOnly = 1;

    private ApplePictureDecoder? _pictures;
    private byte[] _sequence;
    private byte[] _picture;
    private byte[] _buffer;

    public AppleVideoDecoder()
    {
        _sequence = [];
        _picture = [];
        _buffer = [];
    }

    // Whether the frame needs no others.
    public static bool IsStart(ReadOnlySpan<byte> frame)
    {
        return frame.Length > StartCodeSize && (frame[StartCodeSize] & 0x1F) == SequenceParameters;
    }

    // Writes the picture into the buffer, which grows when it has to. False means the video has to start again.
    public bool TryDecode(ReadOnlySpan<byte> frame, ref byte[] picture, out int length)
    {
        ArgumentNullException.ThrowIfNull(picture);

        length = 0;

        if (_buffer.Length < frame.Length)
        {
            _buffer = new byte[frame.Length * 2];
        }

        var used = 0;

        while (!frame.IsEmpty)
        {
            if (!TryReadPart(ref frame, out var part))
            {
                return false;
            }

            switch (part[0] & 0x1F)
            {
                case SequenceParameters:
                    Keep(ref _sequence, part);
                    break;
                case PictureParameters:
                    Keep(ref _picture, part);
                    break;
                default:
                    BinaryPrimitives.WriteInt32BigEndian(_buffer.AsSpan(used), part.Length);
                    part.CopyTo(_buffer.AsSpan(used + StartCodeSize));
                    used += StartCodeSize + part.Length;
                    break;
            }
        }

        _pictures ??= Open();
        var pixels = _pictures is null ? 0 : _pictures.Decode(_buffer.AsSpan(0, used));

        if (pixels == 0)
        {
            Close();
            return false;
        }

        length = Copy(pixels, ref picture);
        return length > 0;
    }

    public void Dispose()
    {
        Close();
    }

    // Parts are separated by 0 0 0 1, which never appears inside one.
    private static bool TryReadPart(ref ReadOnlySpan<byte> frame, out ReadOnlySpan<byte> part)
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

    private void Keep(ref byte[] known, ReadOnlySpan<byte> part)
    {
        if (!part.SequenceEqual(known))
        {
            known = part.ToArray();
            Close();
        }
    }

    private ApplePictureDecoder? Open()
    {
        if (_sequence.Length == 0 || _picture.Length == 0)
        {
            return null;
        }

        fixed (byte* sequence = _sequence, picture = _picture)
        {
            var sets = stackalloc byte*[] { sequence, picture };
            var sizes = stackalloc nuint[] { (nuint)_sequence.Length, (nuint)_picture.Length };
            nint format;
            return CMVideoFormatDescriptionCreateFromH264ParameterSets(0, 2, sets, sizes, StartCodeSize, &format) == 0 ? new ApplePictureDecoder(format, ApplePictureDecoder.Bgra) : null;
        }
    }

    private void Close()
    {
        _pictures?.Dispose();
        _pictures = null;
    }

    private static int Copy(nint pixels, ref byte[] picture)
    {
        if (CVPixelBufferLockBaseAddress(pixels, ReadOnly) != 0)
        {
            return 0;
        }

        var width = (int)CVPixelBufferGetWidth(pixels);
        var height = (int)CVPixelBufferGetHeight(pixels);
        var length = RawPicture.GetLength(width, height);

        if (picture.Length < length)
        {
            picture = new byte[length];
        }

        RawPicture.WriteHeader(picture, width, height);
        var source = CVPixelBufferGetBaseAddress(pixels);
        var stride = (nint)CVPixelBufferGetBytesPerRow(pixels);
        var target = picture.AsSpan(RawPicture.HeaderSize, length - RawPicture.HeaderSize);
        var row = width * RawPicture.PixelSize;

        for (var y = 0; y < height; y++)
        {
            new ReadOnlySpan<byte>(source + y * stride, row).CopyTo(target.Slice(y * row, row));
        }

        _ = CVPixelBufferUnlockBaseAddress(pixels, ReadOnly);
        return length;
    }
}
