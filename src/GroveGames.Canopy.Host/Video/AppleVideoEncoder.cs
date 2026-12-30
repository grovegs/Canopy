using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GroveGames.Canopy.Host.Games;
using static GroveGames.Canopy.Host.Video.AppleMedia;

namespace GroveGames.Canopy.Host.Video;

internal sealed unsafe class AppleVideoEncoder : IVideoEncoder
{
    private const uint H264 = 0x61766331;
    private const uint ValidTime = 1;
    private const int TicksPerSecond = 1000;
    private const int FramesPerSecond = 60;
    private const int StartCodeSize = 4;
    private const int MaxFrames = 2;
    private const nint NormalFrame = 0;
    private const nint KeyFrame = 1;

    private readonly GCHandle _self;
    private readonly nint _bitRateKey;
    private readonly nint _keyFrameOptions;
    private readonly Action _encoded;
    private readonly Lock _lock;
    private readonly byte[][] _frames;
    private readonly int[] _lengths;
    private ApplePicturePool? _pictures;
    private nint _session;
    private int _first;
    private int _count;
    private int _working;
    private int _width;
    private int _height;
    private int _bitRate;
    private volatile bool _needsKeyFrame;
    private bool _disposed;

    public int BitRate => _bitRate;

    public bool CanSubmit
    {
        get
        {
            lock (_lock)
            {
                return _count + _working < MaxFrames;
            }
        }
    }

    public AppleVideoEncoder(int bitRate, Action encoded)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);
        ArgumentNullException.ThrowIfNull(encoded);

        _bitRate = bitRate;
        _encoded = encoded;
        _lock = new Lock();
        _frames = [[], []];
        _lengths = new int[MaxFrames];
        _self = GCHandle.Alloc(this, GCHandleType.Weak);
        _bitRateKey = GetConstant(VideoToolbox, "kVTCompressionPropertyKey_AverageBitRate");
        _keyFrameOptions = CreateDictionary(GetConstant(VideoToolbox, "kVTEncodeFrameOptionKey_ForceKeyFrame"), True);
    }

    public void SetBitRate(int bitRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);

        _bitRate = bitRate;

        if (_session != 0)
        {
            SetNumber(_bitRateKey, bitRate);
        }
    }

    public void RequestKeyFrame()
    {
        _needsKeyFrame = true;
    }

    public bool TrySubmit(ReadOnlySpan<byte> frame, long time)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!CanSubmit || !Nv12Picture.TryRead(frame, out var width, out var height, out var stride) || width < 2 || height < 2)
        {
            return false;
        }

        if (_pictures is null || _pictures.Width != (width & ~1) || _pictures.Height != (height & ~1))
        {
            _pictures?.Dispose();
            _pictures = new ApplePicturePool(width, height);
        }

        var pixels = _pictures.Create();

        if (pixels == 0)
        {
            return false;
        }

        var isSubmitted = TryFill(pixels, frame[Nv12Picture.HeaderSize..], width & ~1, height, stride) && TrySubmit(pixels, time);
        CFRelease(pixels);
        return isSubmitted;
    }

    public bool TrySubmit(nint pixels, long time)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!CanSubmit || !Prepare((int)CVPixelBufferGetWidth(pixels), (int)CVPixelBufferGetHeight(pixels)))
        {
            return false;
        }

        AppleColors.Tag(pixels);
        var isKeyFrame = _needsKeyFrame;
        _needsKeyFrame = false;

        lock (_lock)
        {
            _working++;
        }

        if (VTCompressionSessionEncodeFrame(_session, pixels, new MediaTime(time, TicksPerSecond, ValidTime), default, isKeyFrame ? _keyFrameOptions : 0, isKeyFrame ? KeyFrame : NormalFrame, null) == 0)
        {
            return true;
        }

        lock (_lock)
        {
            _working--;
        }

        Close();
        return false;
    }

    public bool TryTake(ref byte[] buffer, out int length)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        lock (_lock)
        {
            if (_count == 0)
            {
                length = 0;
                return false;
            }

            (_frames[_first], buffer) = (buffer, _frames[_first]);
            length = _lengths[_first];
            _first = (_first + 1) % MaxFrames;
            _count--;
            return true;
        }
    }

    public void Finish()
    {
        if (_session != 0)
        {
            _ = VTCompressionSessionCompleteFrames(_session, default);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Close();
        _pictures?.Dispose();
        CFRelease(_keyFrameOptions);
        _self.Free();
    }

    private static bool TryFill(nint pixels, ReadOnlySpan<byte> picture, int width, int height, int stride)
    {
        if (CVPixelBufferLockBaseAddress(pixels, 0) != 0)
        {
            return false;
        }

        CopyPlane(picture, stride, pixels, 0, width, height & ~1);
        CopyPlane(picture[(height * stride)..], stride, pixels, 1, width, height / 2);
        return CVPixelBufferUnlockBaseAddress(pixels, 0) == 0;
    }

    private static void CopyPlane(ReadOnlySpan<byte> source, int sourceStride, nint pixels, nuint plane, int width, int height)
    {
        var target = CVPixelBufferGetBaseAddressOfPlane(pixels, plane);
        var stride = (nint)CVPixelBufferGetBytesPerRowOfPlane(pixels, plane);

        for (var y = 0; y < height; y++)
        {
            source.Slice(y * sourceStride, width).CopyTo(new Span<byte>(target + y * stride, width));
        }
    }

    private bool Prepare(int width, int height)
    {
        if (_session != 0 && width == _width && height == _height)
        {
            return true;
        }

        Close();
        nint session;

        if (VTCompressionSessionCreate(0, Math.Max(width & ~1, 2), Math.Max(height & ~1, 2), H264, 0, 0, 0, &OnEncoded, GCHandle.ToIntPtr(_self), &session) != 0)
        {
            return false;
        }

        _session = session;
        _width = width;
        _height = height;
        _needsKeyFrame = true;
        Set("kVTCompressionPropertyKey_RealTime", True);
        Set("kVTCompressionPropertyKey_AllowFrameReordering", False);
        Set("kVTCompressionPropertyKey_ProfileLevel", GetConstant(VideoToolbox, "kVTProfileLevel_H264_High_AutoLevel"));

        Set("kVTCompressionPropertyKey_YCbCrMatrix", AppleColors.Matrix);
        Set("kVTCompressionPropertyKey_ColorPrimaries", AppleColors.Primaries);
        Set("kVTCompressionPropertyKey_TransferFunction", AppleColors.Transfer);
        SetNumber(GetConstant(VideoToolbox, "kVTCompressionPropertyKey_ExpectedFrameRate"), FramesPerSecond);

        SetNumber(GetConstant(VideoToolbox, "kVTCompressionPropertyKey_MaxKeyFrameInterval"), int.MaxValue);
        SetNumber(_bitRateKey, _bitRate);
        return true;
    }

    private void Set(string name, nint value)
    {
        _ = VTSessionSetProperty(_session, GetConstant(VideoToolbox, name), value);
    }

    private void SetNumber(nint key, int value)
    {
        var number = CreateNumber(value);
        _ = VTSessionSetProperty(_session, key, number);
        CFRelease(number);
    }

    private void Close()
    {
        if (_session != 0)
        {
            Finish();
            VTCompressionSessionInvalidate(_session);
            CFRelease(_session);
            _session = 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnEncoded(nint context, nint frame, int status, uint flags, nint sample)
    {
        if (GCHandle.FromIntPtr(context).Target is AppleVideoEncoder encoder)
        {
            encoder.Receive(status == 0 ? sample : 0, frame == KeyFrame);
        }
    }

    private void Receive(nint sample, bool isKeyFrame)
    {
        lock (_lock)
        {
            _working--;
            var slot = (_first + _count) % MaxFrames;
            _lengths[slot] = sample == 0 ? 0 : Copy(sample, isKeyFrame, ref _frames[slot]);

            if (_lengths[slot] > 0)
            {
                _count++;
            }
            else
            {
                _needsKeyFrame = true;
            }
        }

        _encoded();
    }

    // The hardware puts the length in front of each part. The standard stream has a start code there, which is as long.
    private static int Copy(nint sample, bool isKeyFrame, ref byte[] buffer)
    {
        var data = CMSampleBufferGetDataBuffer(sample);

        if (data == 0)
        {
            return 0;
        }

        var length = (int)CMBlockBufferGetDataLength(data);
        var start = isKeyFrame ? CopyParameters(CMSampleBufferGetFormatDescription(sample), length, ref buffer) : 0;
        EnsureSize(ref buffer, start + length, start);

        fixed (byte* target = buffer)
        {
            if (CMBlockBufferCopyDataBytes(data, 0, (nuint)length, target + start) != 0)
            {
                return 0;
            }
        }

        var rest = buffer.AsSpan(start, length);

        while (rest.Length > StartCodeSize)
        {
            var size = BinaryPrimitives.ReadInt32BigEndian(rest);
            BinaryPrimitives.WriteInt32BigEndian(rest, 1);

            if (size <= 0 || size > rest.Length - StartCodeSize)
            {
                return 0;
            }

            rest = rest[(StartCodeSize + size)..];
        }

        return start + length;
    }

    private static int CopyParameters(nint format, int following, ref byte[] buffer)
    {
        var length = 0;

        for (nuint i = 0; i < 2; i++)
        {
            byte* set;
            nuint size;

            if (CMVideoFormatDescriptionGetH264ParameterSetAtIndex(format, i, &set, &size, null, null) != 0)
            {
                return 0;
            }

            EnsureSize(ref buffer, length + StartCodeSize + (int)size + following, length);
            BinaryPrimitives.WriteInt32BigEndian(buffer.AsSpan(length), 1);
            new ReadOnlySpan<byte>(set, (int)size).CopyTo(buffer.AsSpan(length + StartCodeSize));
            length += StartCodeSize + (int)size;
        }

        return length;
    }

    private static void EnsureSize(ref byte[] buffer, int size, int used)
    {
        if (buffer.Length < size)
        {
            var larger = new byte[size * 2];
            buffer.AsSpan(0, used).CopyTo(larger);
            buffer = larger;
        }
    }
}
