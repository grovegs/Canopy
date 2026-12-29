using System.Buffers.Binary;
using GroveGames.Canopy.Host.Games;
using static GroveGames.Canopy.Host.Video.AppleMedia;

namespace GroveGames.Canopy.Host.Video;

internal sealed unsafe class AppleVideoDecoder : IVideoDecoder
{
    private const ulong ReadOnly = 1;

    private readonly FrameBuffer _pictures;
    private readonly Action _decoded;
    private ApplePictureDecoder? _decoder;
    private byte[] _sequence;
    private byte[] _parameters;
    private byte[] _picture;
    private byte[] _buffer;

    public AppleVideoDecoder(FrameBuffer pictures, Action decoded)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(decoded);

        _pictures = pictures;
        _decoded = decoded;
        _sequence = [];
        _parameters = [];
        _picture = [];
        _buffer = [];
    }

    public bool TryDecode(ReadOnlySpan<byte> frame)
    {
        if (_buffer.Length < frame.Length)
        {
            _buffer = new byte[frame.Length * 2];
        }

        var used = 0;

        while (!frame.IsEmpty)
        {
            if (!VideoStream.TryReadPart(ref frame, out var part))
            {
                return false;
            }

            switch (VideoStream.GetKind(part))
            {
                case VideoStream.SequenceParameters:
                    Keep(ref _sequence, part);
                    break;
                case VideoStream.PictureParameters:
                    Keep(ref _parameters, part);
                    break;
                default:
                    BinaryPrimitives.WriteInt32BigEndian(_buffer.AsSpan(used), part.Length);
                    part.CopyTo(_buffer.AsSpan(used + VideoStream.StartCodeSize));
                    used += VideoStream.StartCodeSize + part.Length;
                    break;
            }
        }

        _decoder ??= Open();
        var pixels = _decoder is null ? 0 : _decoder.Decode(_buffer.AsSpan(0, used));

        if (pixels == 0)
        {
            Close();
            return false;
        }

        var length = Copy(pixels, ref _picture);

        if (length == 0)
        {
            return false;
        }

        _pictures.Trade(ref _picture, length);
        _decoded();
        return true;
    }

    public void Dispose()
    {
        Close();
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
        if (_sequence.Length == 0 || _parameters.Length == 0)
        {
            return null;
        }

        fixed (byte* sequence = _sequence, parameters = _parameters)
        {
            var sets = stackalloc byte*[] { sequence, parameters };
            var sizes = stackalloc nuint[] { (nuint)_sequence.Length, (nuint)_parameters.Length };
            nint format;
            return CMVideoFormatDescriptionCreateFromH264ParameterSets(0, 2, sets, sizes, VideoStream.StartCodeSize, &format) == 0 ? new ApplePictureDecoder(format, ApplePictureDecoder.Bgra) : null;
        }
    }

    private void Close()
    {
        _decoder?.Dispose();
        _decoder = null;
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
