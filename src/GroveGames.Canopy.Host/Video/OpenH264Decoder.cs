using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Video;

internal sealed unsafe class OpenH264Decoder : IVideoDecoder
{
    private const int SettingsSize = 32;
    private const int InfoSize = 72;
    private const int InitializeFunction = 0;
    private const int UninitializeFunction = 1;
    private const int DecodeFunction = 3;
    private const int FlushFunction = 5;
    private const int SetFunction = 8;
    private const int TraceOption = 9;

    private readonly FrameBuffer _pictures;
    private readonly Action _decoded;
    private byte[] _picture;
    private byte[] _colors;
    private nint _decoder;
    private bool _disposed;

    public OpenH264Decoder(FrameBuffer pictures, Action decoded)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(decoded);

        _pictures = pictures;
        _decoded = decoded;
        _picture = [];
        _colors = [];
    }

    public bool TryDecode(ReadOnlySpan<byte> frame)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_decoder == 0 && (!VideoStream.IsStart(frame) || !TryOpen()))
        {
            return false;
        }

        var planes = stackalloc byte*[3];
        var info = stackalloc byte[InfoSize];
        new Span<byte>(info, InfoSize).Clear();
        int result;

        fixed (byte* data = frame)
        {
            result = ((delegate* unmanaged[Cdecl]<nint, byte*, int, byte**, byte*, int>)OpenH264.GetFunction(_decoder, DecodeFunction))(_decoder, data, frame.Length, planes, info);
        }

        // The stream of a Mac could change the order of its pictures, so the library keeps one back. It never does.
        if (result == 0 && *(int*)info != 1)
        {
            result = ((delegate* unmanaged[Cdecl]<nint, byte**, byte*, int>)OpenH264.GetFunction(_decoder, FlushFunction))(_decoder, planes, info);
        }

        if (result != 0 || *(int*)info != 1 || !TryShow(planes, (int*)(info + 24)))
        {
            Close();
            return false;
        }

        return true;
    }

    public void Dispose()
    {
        _disposed = true;
        Close();
    }

    private bool TryOpen()
    {
        _decoder = OpenH264.CreateDecoder();

        if (_decoder == 0)
        {
            return false;
        }

        var quiet = 0;
        _ = ((delegate* unmanaged[Cdecl]<nint, int, void*, int>)OpenH264.GetFunction(_decoder, SetFunction))(_decoder, TraceOption, &quiet);
        var settings = stackalloc byte[SettingsSize];
        new Span<byte>(settings, SettingsSize).Clear();
        settings[12] = byte.MaxValue;

        if (((delegate* unmanaged[Cdecl]<nint, byte*, int>)OpenH264.GetFunction(_decoder, InitializeFunction))(_decoder, settings) == 0)
        {
            return true;
        }

        Close();
        return false;
    }

    // The information has the width, the height, the format and the two strides.
    private bool TryShow(byte** planes, int* information)
    {
        var (width, height, stride, colorStride) = (information[0], information[1], information[3], information[4]);

        if (width <= 0 || height <= 0 || stride < width || colorStride < (width + 1) / 2 || planes[0] is null || planes[1] is null || planes[2] is null)
        {
            return false;
        }

        var length = RawPicture.GetLength(width, height);

        if (_picture.Length < length)
        {
            _picture = new byte[length];
        }

        RawPicture.WriteHeader(_picture, width, height);
        var picture = new YuvPicture(new YuvPlane(0, 1, stride), new YuvPlane(planes[1] - planes[0], 1, colorStride), new YuvPlane(planes[2] - planes[0], 1, colorStride), width, height);

        fixed (byte* target = &_picture[RawPicture.HeaderSize])
        {
            picture.ToBgra(planes[0], ref _colors, target);
        }

        _pictures.Trade(ref _picture, length);
        _decoded();
        return true;
    }

    private void Close()
    {
        if (_decoder != 0)
        {
            _ = ((delegate* unmanaged[Cdecl]<nint, int>)OpenH264.GetFunction(_decoder, UninitializeFunction))(_decoder);
            OpenH264.DestroyDecoder(_decoder);
            _decoder = 0;
        }
    }
}
