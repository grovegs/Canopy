using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using static GroveGames.Canopy.Host.Video.WindowsMedia;

namespace GroveGames.Canopy.Host.Video;

[SupportedOSPlatform("windows")]
internal sealed unsafe class WindowsVideoSession : IVideoSession
{
    private const int FramesPerSecond = 60;
    private const int TicksPerMillisecond = 10_000;
    private const int MainProfile = 77;
    private const int Progressive = 2;
    private const int Bt709 = 2;
    private const int Bt709Transfer = 5;
    private const int Bt601 = 2;
    private const int VideoRange = 2;
    private const int ConstantBitRate = 0;
    private const int EndlessGroup = 1 << 20;
    private const int NeedInputEvent = 601;
    private const int HaveOutputEvent = 602;
    private const int ProvidesSamples = 0x100 | 0x200;
    private const int StreamStart = 0x10000000;
    private const int StreamBegin = 0x10000003;
    private const int MaxHeader = 1024;
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(2);

    private static readonly Guid s_majorType = new(0x48eba18e, 0xf8c9, 0x4687, 0xbf, 0x11, 0x0a, 0x74, 0xc9, 0xf9, 0x6a, 0x8f);
    private static readonly Guid s_subtype = new(0xf7e34c9a, 0x42e8, 0x4714, 0xb7, 0x4b, 0xcb, 0x29, 0xd7, 0x2c, 0x35, 0xe5);
    private static readonly Guid s_averageBitRate = new(0x20332624, 0xfb0d, 0x4d9e, 0xbd, 0x0d, 0xcb, 0xf6, 0x78, 0x6c, 0x10, 0x2e);
    private static readonly Guid s_frameSize = new(0x1652c33d, 0xd6b2, 0x4012, 0xb8, 0x34, 0x72, 0x03, 0x08, 0x49, 0xa3, 0x7d);
    private static readonly Guid s_frameRate = new(0xc459a2e8, 0x3d2c, 0x4e44, 0xb1, 0x32, 0xfe, 0xe5, 0x15, 0x6c, 0x7b, 0xb0);
    private static readonly Guid s_pixelRatio = new(0xc6376a1e, 0x8d0a, 0x4027, 0xbe, 0x45, 0x6d, 0x9a, 0x0a, 0xd3, 0x9b, 0xb6);
    private static readonly Guid s_interlace = new(0xe2724bb8, 0xe676, 0x4806, 0xb4, 0xb2, 0xa8, 0xd6, 0xef, 0xb4, 0x4c, 0xcd);
    private static readonly Guid s_profile = new(0xad76a80b, 0x2d5c, 0x4e0b, 0xb3, 0x75, 0x64, 0xe5, 0x20, 0x13, 0x70, 0x36);
    private static readonly Guid s_header = new(0x3c036de7, 0x3ad0, 0x4c9e, 0x92, 0x16, 0xee, 0x6d, 0x6a, 0xc2, 0x1c, 0xb3);
    private static readonly Guid s_stride = new(0x644b4e48, 0x1e02, 0x4516, 0xb0, 0xeb, 0xc0, 0x1c, 0xa9, 0xd4, 0x9a, 0xc6);
    private static readonly Guid s_matrix = new(0x3e23d450, 0x2c75, 0x4d25, 0xa0, 0x0e, 0xb9, 0x16, 0x70, 0xd1, 0x23, 0x27);
    private static readonly Guid s_primaries = new(0xdbfbe4d7, 0x0740, 0x4ee0, 0x81, 0x92, 0x85, 0x0a, 0xb0, 0xe2, 0x19, 0x35);
    private static readonly Guid s_transfer = new(0x5fb0fce9, 0xbe5c, 0x4935, 0xa8, 0x11, 0xec, 0x83, 0x8f, 0x8e, 0xed, 0x93);
    private static readonly Guid s_range = new(0xc21b8ee5, 0xb956, 0x4071, 0x8d, 0xaf, 0x32, 0x5e, 0xdf, 0x5c, 0xab, 0x11);
    private static readonly Guid s_unlock = new(0xe5666d6b, 0x3422, 0x4eb6, 0xa4, 0x21, 0xda, 0x7d, 0xb1, 0xf8, 0xe2, 0x07);
    private static readonly Guid s_lowLatency = new(0x9c27891a, 0xed7a, 0x40e1, 0x88, 0xe8, 0xb2, 0x27, 0x27, 0xa0, 0x24, 0xee);
    private static readonly Guid s_rateControl = new(0x1c0608e9, 0x370c, 0x4710, 0x8a, 0x58, 0xcb, 0x61, 0x81, 0xc4, 0x24, 0x23);
    private static readonly Guid s_meanBitRate = new(0xf7222374, 0x2144, 0x4815, 0xb5, 0x50, 0xa3, 0x7f, 0x8e, 0x12, 0xee, 0x52);
    private static readonly Guid s_groupSize = new(0x95f31b26, 0x95a4, 0x41aa, 0x93, 0x03, 0x24, 0x6a, 0x7f, 0xc6, 0xee, 0xf1);
    private static readonly Guid s_laterPictures = new(0x8d390aac, 0xdc5c, 0x4200, 0xb5, 0x7f, 0x81, 0x4d, 0x04, 0xba, 0xba, 0xb2);
    private static readonly Guid s_keyFrame = new(0x398c1b98, 0x8353, 0x475a, 0x9e, 0xf2, 0x8f, 0x26, 0x5d, 0x26, 0x03, 0x45);
    private static readonly Guid s_codecApi = new(0x901db4c7, 0x31ce, 0x41a2, 0x85, 0xdc, 0x8f, 0xa0, 0xbf, 0x41, 0xb8, 0xda);
    private static readonly Guid s_events = new(0x2cd0bd52, 0xbcd5, 0x4b89, 0xb6, 0x2c, 0xea, 0xdc, 0x0c, 0x03, 0x1e, 0x7d);
    private static readonly Guid s_shutdown = new(0x97ec2ea4, 0x0e42, 0x4937, 0x97, 0xac, 0x9d, 0x6d, 0x32, 0x88, 0x24, 0xe1);

    private readonly int _width;
    private readonly int _height;
    private readonly bool _isHardware;
    private readonly byte[] _header;
    private readonly SemaphoreSlim _needsInput;
    private readonly SemaphoreSlim _hasOutput;
    private nint _transform;
    private nint _codec;
    private Thread? _reader;
    private int _headerLength;
    private bool _disposed;

    public bool IsOpen => _transform != 0;
    public int Width => _width;
    public int Height => _height;

    public WindowsVideoSession(int width, int height, int bitRate, bool isHardware)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);

        _width = width;
        _height = height;
        _isHardware = isHardware;
        _header = new byte[MaxHeader];
        _needsInput = new SemaphoreSlim(0);
        _hasOutput = new SemaphoreSlim(0);

        foreach (var transform in CreateEncoders(isHardware ? Hardware : Software))
        {
            if (_transform == 0 && TryOpen(transform, bitRate))
            {
                continue;
            }

            Shutdown(transform);
        }
    }

    public void SetBitRate(int bitRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);

        SetOption(_codec, s_meanBitRate, bitRate);
    }

    public int Encode(ReadOnlySpan<byte> picture, long time, bool isKeyFrame, ref byte[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfLessThan(picture.Length, _width * _height * 3 / 2);

        if (_isHardware && !_needsInput.Wait(s_patience))
        {
            return 0;
        }

        if (isKeyFrame)
        {
            SetOption(_codec, s_keyFrame, 1);
        }

        var sample = CreateSample(picture[..(_width * _height * 3 / 2)], time);

        if (sample == 0)
        {
            return 0;
        }

        var result = ((delegate* unmanaged[Stdcall]<nint, uint, nint, uint, int>)GetFunction(_transform, 24))(_transform, 0, sample, 0);
        Release(sample);
        return result < 0 ? 0 : TakeOutput(ref buffer);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_transform != 0)
        {
            Release(_codec);
            Shutdown(_transform);
            _transform = 0;
        }

        _reader?.Join(s_patience);
    }

    private static void Shutdown(nint transform)
    {
        if (Query(transform, s_shutdown) is not 0 and var shutdown)
        {
            _ = ((delegate* unmanaged[Stdcall]<nint, int>)GetFunction(shutdown, 3))(shutdown);
            Release(shutdown);
        }

        Release(transform);
    }

    private bool TryOpen(nint transform, int bitRate)
    {
        nint attributes;

        if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)GetFunction(transform, 8))(transform, &attributes) >= 0 && attributes != 0)
        {
            Set(attributes, s_unlock, 1);
            Set(attributes, s_lowLatency, 1);
            Release(attributes);
        }

        var codec = Query(transform, s_codecApi);
        SetOption(codec, s_lowLatency, 1, isBoolean: true);
        SetOption(codec, s_rateControl, ConstantBitRate);
        SetOption(codec, s_meanBitRate, bitRate);
        SetOption(codec, s_groupSize, EndlessGroup);
        SetOption(codec, s_laterPictures, 0);

        if (!SetType(transform, 16, H264, bitRate) || !SetType(transform, 15, Nv12, 0) || (_isHardware && !TryListen(transform)))
        {
            Release(codec);
            return false;
        }

        SendMessage(transform, StreamStart);
        SendMessage(transform, StreamBegin);
        _transform = transform;
        _codec = codec;
        return true;
    }

    private bool SetType(nint transform, int function, in Guid format, int bitRate)
    {
        if (MFCreateMediaType(out var type) < 0)
        {
            return false;
        }

        Set(type, s_majorType, VideoData);
        Set(type, s_subtype, format);
        Set(type, s_frameSize, _width, _height);
        Set(type, s_frameRate, FramesPerSecond, 1);
        Set(type, s_pixelRatio, 1, 1);
        Set(type, s_interlace, Progressive);
        Set(type, s_matrix, Bt601);
        Set(type, s_primaries, Bt709);
        Set(type, s_transfer, Bt709Transfer);
        Set(type, s_range, VideoRange);

        if (bitRate > 0)
        {
            Set(type, s_averageBitRate, bitRate);
            Set(type, s_profile, MainProfile);
        }
        else
        {
            Set(type, s_stride, _width);
        }

        var result = ((delegate* unmanaged[Stdcall]<nint, uint, nint, uint, int>)GetFunction(transform, function))(transform, 0, type, 0);
        Release(type);
        return result >= 0;
    }

    private bool TryListen(nint transform)
    {
        var events = Query(transform, s_events);

        if (events == 0)
        {
            return false;
        }

        _reader = new Thread(() => ReadEvents(events)) { IsBackground = true, Name = "Video encoder" };
        _reader.Start();
        return true;
    }

    private void ReadEvents(nint events)
    {
        nint message;

        while (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)GetFunction(events, 3))(events, 0, &message) >= 0)
        {
            int kind;
            _ = ((delegate* unmanaged[Stdcall]<nint, int*, int>)GetFunction(message, 33))(message, &kind);
            Release(message);

            if (kind == NeedInputEvent)
            {
                _needsInput.Release();
            }
            else if (kind == HaveOutputEvent)
            {
                _hasOutput.Release();
            }
        }

        Release(events);
    }

    private static void SendMessage(nint transform, int message)
    {
        _ = ((delegate* unmanaged[Stdcall]<nint, int, nint, int>)GetFunction(transform, 23))(transform, message, 0);
    }

    private static nint CreateSample(ReadOnlySpan<byte> picture, long time)
    {
        if (MFCreateMemoryBuffer(picture.Length, out var buffer) < 0)
        {
            return 0;
        }

        byte* data;

        if (((delegate* unmanaged[Stdcall]<nint, byte**, int*, int*, int>)GetFunction(buffer, 3))(buffer, &data, null, null) < 0 || MFCreateSample(out var sample) < 0)
        {
            Release(buffer);
            return 0;
        }

        picture.CopyTo(new Span<byte>(data, picture.Length));
        _ = ((delegate* unmanaged[Stdcall]<nint, int>)GetFunction(buffer, 4))(buffer);
        _ = ((delegate* unmanaged[Stdcall]<nint, int, int>)GetFunction(buffer, 6))(buffer, picture.Length);
        _ = ((delegate* unmanaged[Stdcall]<nint, nint, int>)GetFunction(sample, 42))(sample, buffer);
        _ = ((delegate* unmanaged[Stdcall]<nint, long, int>)GetFunction(sample, 36))(sample, time * TicksPerMillisecond);
        _ = ((delegate* unmanaged[Stdcall]<nint, long, int>)GetFunction(sample, 38))(sample, 1000 * TicksPerMillisecond / FramesPerSecond);
        Release(buffer);
        return sample;
    }

    private int TakeOutput(ref byte[] buffer)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (_isHardware && !_hasOutput.Wait(s_patience))
            {
                return 0;
            }

            var information = stackalloc int[3];
            _ = ((delegate* unmanaged[Stdcall]<nint, uint, int*, int>)GetFunction(_transform, 7))(_transform, 0, information);
            var output = default(OutputBuffer);

            if ((information[0] & ProvidesSamples) == 0)
            {
                output.Sample = CreateEmptySample(Math.Max(information[1], _width * _height * 3 / 2));
            }

            uint status;
            var result = ((delegate* unmanaged[Stdcall]<nint, uint, uint, OutputBuffer*, uint*, int>)GetFunction(_transform, 25))(_transform, 0, 1, &output, &status);
            Release(output.Events);

            if (result == StreamChanged)
            {
                Release(output.Sample);
                AcceptChange();
                continue;
            }

            var length = result >= 0 && output.Sample != 0 ? Copy(output.Sample, ref buffer) : 0;
            Release(output.Sample);
            return length;
        }

        return 0;
    }

    private void AcceptChange()
    {
        nint type;

        if (((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, int>)GetFunction(_transform, 14))(_transform, 0, 0, &type) >= 0)
        {
            _ = ((delegate* unmanaged[Stdcall]<nint, uint, nint, uint, int>)GetFunction(_transform, 16))(_transform, 0, type, 0);
            Release(type);
        }
    }

    private static nint CreateEmptySample(int length)
    {
        if (MFCreateMemoryBuffer(length, out var buffer) < 0 || MFCreateSample(out var sample) < 0)
        {
            return 0;
        }

        _ = ((delegate* unmanaged[Stdcall]<nint, nint, int>)GetFunction(sample, 42))(sample, buffer);
        Release(buffer);
        return sample;
    }

    private int Copy(nint sample, ref byte[] buffer)
    {
        nint content;

        if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)GetFunction(sample, 41))(sample, &content) < 0)
        {
            return 0;
        }

        byte* data;
        int length;
        var used = 0;

        if (((delegate* unmanaged[Stdcall]<nint, byte**, int*, int*, int>)GetFunction(content, 3))(content, &data, null, &length) >= 0)
        {
            ReadHeader();
            used = EncodedPicture.Convert(new ReadOnlySpan<byte>(data, length), _header.AsSpan(0, _headerLength), ref buffer);
            _ = ((delegate* unmanaged[Stdcall]<nint, int>)GetFunction(content, 4))(content);
        }

        Release(content);
        return used;
    }

    private void ReadHeader()
    {
        nint type;

        if (_headerLength > 0 || ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)GetFunction(_transform, 18))(_transform, 0, &type) < 0)
        {
            return;
        }

        fixed (Guid* key = &s_header)
        fixed (byte* target = _header)
        {
            int length;

            if (((delegate* unmanaged[Stdcall]<nint, Guid*, byte*, int, int*, int>)GetFunction(type, 15))(type, key, target, MaxHeader, &length) >= 0)
            {
                _headerLength = length;
            }
        }

        Release(type);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OutputBuffer
    {
        public uint Stream;
        public nint Sample;
        public uint Status;
        public nint Events;
    }
}
