using System.Runtime.CompilerServices;

namespace GroveGames.Canopy.Host.Video;

// The numbers are the places of the fields in codec_app_def.h of OpenH264 2.7.0, which are the same on every 64-bit system.
internal sealed unsafe class OpenH264Session : IVideoSession
{
    private const int SettingsSize = 924;
    private const int LayerStart = 32;
    private const int ColorStart = LayerStart + 184;
    private const int PictureSize = 80;
    private const int ResultSize = 7192;
    private const int ResultLayers = 8;
    private const int ResultLayerSize = 56;
    private const int ResultKind = 7176;
    private const int InitializeFunction = 1;
    private const int DefaultsFunction = 2;
    private const int UninitializeFunction = 3;
    private const int EncodeFunction = 4;
    private const int KeyFrameFunction = 6;
    private const int SetFunction = 7;
    private const int BitRateOption = 5;
    private const int TraceOption = 25;
    private const int PlanarColors = 23;
    private const int SkippedFrame = 4;
    private const int FixedSlices = 1;
    private const int BitRateControl = 1;
    private const int MaxSlices = 4;
    private const int FramesPerSecond = 60;
    private const byte UnspecifiedFormat = 5;
    private const byte Bt709 = 1;
    private const byte Bt601 = 6;

    private readonly nint _encoder;
    private readonly int _width;
    private readonly int _height;
    private readonly bool _isOpen;
    private readonly byte[] _colors;
    private bool _disposed;

    public bool IsOpen => _isOpen;
    public int Width => _width;
    public int Height => _height;

    public OpenH264Session(int width, int height, int bitRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 16);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 16);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);

        _width = width;
        _height = height;
        _colors = new byte[width * height / 2];
        _encoder = OpenH264.CreateEncoder();

        if (_encoder == 0)
        {
            return;
        }

        var quiet = 0;
        Set(TraceOption, &quiet);
        var settings = stackalloc byte[SettingsSize];
        _ = ((delegate* unmanaged[Cdecl]<nint, byte*, int>)OpenH264.GetFunction(_encoder, DefaultsFunction))(_encoder, settings);
        var slices = Math.Clamp(Environment.ProcessorCount / 2, 1, MaxSlices);
        Write(settings, 0, 0);
        Write(settings, 4, width);
        Write(settings, 8, height);
        Write(settings, 12, bitRate);
        Write(settings, 16, BitRateControl);
        Write(settings, 20, BitConverter.SingleToInt32Bits(FramesPerSecond));
        Write(settings, 832, 0);
        Write(settings, 836, 0);
        Write(settings, 840, 1);
        Write(settings, 844, 0);
        Write(settings, 856, 0);
        settings[860] = 0;
        Write(settings, 864, 0);
        settings[892] = (byte)slices;
        settings[893] = 0;
        Write(settings, LayerStart, width);
        Write(settings, LayerStart + 4, height);
        Write(settings, LayerStart + 8, BitConverter.SingleToInt32Bits(FramesPerSecond));
        Write(settings, LayerStart + 12, bitRate);
        Write(settings, LayerStart + 16, 0);
        Write(settings, LayerStart + 32, slices > 1 ? FixedSlices : 0);
        Write(settings, LayerStart + 36, slices);
        settings[ColorStart] = 1;
        settings[ColorStart + 1] = UnspecifiedFormat;
        settings[ColorStart + 2] = 0;
        settings[ColorStart + 3] = 1;
        settings[ColorStart + 4] = Bt709;
        settings[ColorStart + 5] = Bt709;
        settings[ColorStart + 6] = Bt601;
        _isOpen = ((delegate* unmanaged[Cdecl]<nint, byte*, int>)OpenH264.GetFunction(_encoder, InitializeFunction))(_encoder, settings) == 0;
    }

    public void SetBitRate(int bitRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);

        var values = stackalloc int[] { 4, bitRate };
        Set(BitRateOption, values);
    }

    [SkipLocalsInit]
    public int Encode(ReadOnlySpan<byte> picture, long time, bool isKeyFrame, ref byte[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentOutOfRangeException.ThrowIfLessThan(picture.Length, _width * _height * 3 / 2);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (isKeyFrame)
        {
            _ = ((delegate* unmanaged[Cdecl]<nint, byte, int>)OpenH264.GetFunction(_encoder, KeyFrameFunction))(_encoder, 1);
        }

        var source = stackalloc byte[PictureSize];
        var result = stackalloc byte[ResultSize];
        new Span<byte>(source, PictureSize).Clear();
        new Span<byte>(result, ResultSize).Clear();

        fixed (byte* light = picture, color = _colors)
        {
            VideoColors.Split(light + _width * _height, color, color + _width * _height / 4, _width * _height / 4);
            Write(source, 0, PlanarColors);
            Write(source, 4, _width);
            Write(source, 8, _width / 2);
            Write(source, 12, _width / 2);
            *(byte**)(source + 24) = light;
            *(byte**)(source + 32) = color;
            *(byte**)(source + 40) = color + _width * _height / 4;
            Write(source, 56, _width);
            Write(source, 60, _height);
            *(long*)(source + 64) = time;

            if (((delegate* unmanaged[Cdecl]<nint, byte*, byte*, int>)OpenH264.GetFunction(_encoder, EncodeFunction))(_encoder, source, result) != 0 || *(int*)(result + ResultKind) == SkippedFrame)
            {
                return 0;
            }
        }

        return Copy(result, ref buffer);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_encoder != 0)
        {
            _ = ((delegate* unmanaged[Cdecl]<nint, int>)OpenH264.GetFunction(_encoder, UninitializeFunction))(_encoder);
            OpenH264.DestroyEncoder(_encoder);
        }
    }

    private static void Write(byte* target, int offset, int value)
    {
        *(int*)(target + offset) = value;
    }

    private static int Copy(byte* result, ref byte[] buffer)
    {
        var used = 0;

        for (var i = 0; i < *(int*)result; i++)
        {
            var layer = result + ResultLayers + i * ResultLayerSize;
            var lengths = *(int**)(layer + 24);
            var length = 0;

            for (var part = 0; part < *(int*)(layer + 16); part++)
            {
                length += lengths[part];
            }

            if (buffer.Length < used + length)
            {
                Array.Resize(ref buffer, (used + length) * 2);
            }

            new ReadOnlySpan<byte>(*(byte**)(layer + 32), length).CopyTo(buffer.AsSpan(used));
            used += length;
        }

        return used;
    }

    private void Set(int option, void* value)
    {
        _ = ((delegate* unmanaged[Cdecl]<nint, int, void*, int>)OpenH264.GetFunction(_encoder, SetFunction))(_encoder, option, value);
    }
}
