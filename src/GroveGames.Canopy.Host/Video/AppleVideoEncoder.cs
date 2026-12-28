using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GroveGames.Canopy.Host.Games;
using static GroveGames.Canopy.Host.Video.AppleMedia;

namespace GroveGames.Canopy.Host.Video;

// Turns the JPEGs of a game into H.264 with the media hardware. Every frame needs the ones before it, so all have to arrive.
internal sealed unsafe class AppleVideoEncoder : IDisposable
{
    private const uint Jpeg = 0x6A706567;
    private const uint H264 = 0x61766331;
    private const uint ValidTime = 1;
    private const int TicksPerSecond = 1000;
    private const int FramesPerSecond = 60;
    private const int StartCodeSize = 4;

    private readonly GCHandle _self;
    private readonly nint _bitRateKey;
    private readonly nint _keyFrameOptions;
    private ApplePictureDecoder? _pictures;
    private nint _session;
    private byte[] _buffer;
    private int _length;
    private int _width;
    private int _height;
    private int _bitRate;
    private bool _needsKeyFrame;
    private bool _disposed;

    // In bits per second.
    public int BitRate => _bitRate;

    public AppleVideoEncoder(int bitRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);

        _bitRate = bitRate;
        _buffer = [];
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

    // The next frame then needs no others.
    public void RequestKeyFrame()
    {
        _needsKeyFrame = true;
    }

    // The frame is valid until the next call. The time is in milliseconds and only grows.
    public bool TryEncode(ReadOnlySpan<byte> jpeg, long time, out ReadOnlyMemory<byte> frame)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        frame = default;

        if (!JpegSize.TryRead(jpeg, out var width, out var height) || !Prepare(width, height) || _pictures!.Decode(jpeg) is not (not 0 and var pixels))
        {
            return false;
        }

        _length = 0;
        var result = VTCompressionSessionEncodeFrame(_session, pixels, new MediaTime(time, TicksPerSecond, ValidTime), default, _needsKeyFrame ? _keyFrameOptions : 0, 0, null);

        // Also waits for the callback.
        _ = VTCompressionSessionCompleteFrames(_session, default);

        if (result != 0)
        {
            Close();
        }

        if (_length == 0)
        {
            return false;
        }

        _needsKeyFrame = false;
        frame = _buffer.AsMemory(0, _length);
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Close();
        CFRelease(_keyFrameOptions);
        _self.Free();
    }

    private bool Prepare(int width, int height)
    {
        if (_session != 0 && width == _width && height == _height)
        {
            return true;
        }

        Close();
        nint format;
        nint session;

        if (CMVideoFormatDescriptionCreate(0, Jpeg, width, height, 0, &format) != 0)
        {
            return false;
        }

        _pictures = new ApplePictureDecoder(format, ApplePictureDecoder.VideoRange420);

        // Colors have half the resolution, so both sides are even.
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

        // The colors of a JPEG. Without these a decoder takes them for the ones of television, and everything turns bluish.
        Set("kVTCompressionPropertyKey_YCbCrMatrix", GetConstant(CoreVideo, "kCVImageBufferYCbCrMatrix_ITU_R_601_4"));
        Set("kVTCompressionPropertyKey_ColorPrimaries", GetConstant(CoreVideo, "kCVImageBufferColorPrimaries_ITU_R_709_2"));
        Set("kVTCompressionPropertyKey_TransferFunction", GetConstant(CoreVideo, "kCVImageBufferTransferFunction_ITU_R_709_2"));
        SetNumber(GetConstant(VideoToolbox, "kVTCompressionPropertyKey_ExpectedFrameRate"), FramesPerSecond);

        // Nothing gets lost on the way, so a frame that needs no others comes only on request.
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
            VTCompressionSessionInvalidate(_session);
            CFRelease(_session);
            _session = 0;
        }

        _pictures?.Dispose();
        _pictures = null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnEncoded(nint context, nint frame, int status, uint flags, nint sample)
    {
        if (status == 0 && sample != 0 && GCHandle.FromIntPtr(context).Target is AppleVideoEncoder encoder)
        {
            encoder.Copy(sample);
        }
    }

    // The hardware puts the length in front of each part. The standard stream has a start code there, which is as long.
    private void Copy(nint sample)
    {
        var data = CMSampleBufferGetDataBuffer(sample);

        if (data == 0)
        {
            return;
        }

        var length = (int)CMBlockBufferGetDataLength(data);
        var start = _needsKeyFrame ? CopyParameters(CMSampleBufferGetFormatDescription(sample), length) : 0;
        EnsureSize(start + length, start);

        fixed (byte* target = _buffer)
        {
            if (CMBlockBufferCopyDataBytes(data, 0, (nuint)length, target + start) != 0)
            {
                return;
            }
        }

        var rest = _buffer.AsSpan(start, length);

        while (rest.Length > StartCodeSize)
        {
            var size = BinaryPrimitives.ReadInt32BigEndian(rest);
            BinaryPrimitives.WriteInt32BigEndian(rest, 1);

            if (size <= 0 || size > rest.Length - StartCodeSize)
            {
                return;
            }

            rest = rest[(StartCodeSize + size)..];
        }

        _length = start + length;
    }

    // The two sets that a decoder needs before anything else.
    private int CopyParameters(nint format, int following)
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

            EnsureSize(length + StartCodeSize + (int)size + following, length);
            BinaryPrimitives.WriteInt32BigEndian(_buffer.AsSpan(length), 1);
            new ReadOnlySpan<byte>(set, (int)size).CopyTo(_buffer.AsSpan(length + StartCodeSize));
            length += StartCodeSize + (int)size;
        }

        return length;
    }

    private void EnsureSize(int size, int used)
    {
        if (_buffer.Length < size)
        {
            var larger = new byte[size * 2];
            _buffer.AsSpan(0, used).CopyTo(larger);
            _buffer = larger;
        }
    }
}
