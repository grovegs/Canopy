using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GroveGames.Canopy.Host.Games;
using static GroveGames.Canopy.Host.Video.AppleMedia;

namespace GroveGames.Canopy.Host.Video;

// Turns the pictures of a game into H.264 with the media hardware. Every frame needs the ones before it, so all have to arrive.
// The hardware works on two frames at once. One at a time is too slow for 60 a second at the size of a phone, and a third one only waits.
internal sealed unsafe class AppleVideoEncoder : IDisposable
{
    private const uint Jpeg = 0x6A706567;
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
    private ApplePictureDecoder? _pictures;
    private nint _session;
    private int _first;
    private int _count;
    private int _working;
    private int _width;
    private int _height;
    private int _jpegWidth;
    private int _jpegHeight;
    private int _bitRate;
    private volatile bool _needsKeyFrame;
    private bool _disposed;

    // In bits per second.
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

    // The action comes from a thread of the system when a frame can be taken.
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

    // The next frame then needs no others.
    public void RequestKeyFrame()
    {
        _needsKeyFrame = true;
    }

    public bool TrySubmit(ReadOnlySpan<byte> jpeg, long time)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!CanSubmit || !JpegSize.TryRead(jpeg, out var width, out var height) || !PrepareJpeg(width, height))
        {
            return false;
        }

        var pixels = _pictures!.Decode(jpeg);
        return pixels != 0 && TrySubmit(pixels, time);
    }

    // Takes a pixel buffer. The time is in milliseconds and only grows. Returns before the frame is encoded.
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

        // Then the callback does not come.
        lock (_lock)
        {
            _working--;
        }

        Close();
        return false;
    }

    // Trades the caller's buffer for the one with the oldest frame, so nothing is copied.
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

    // Waits until everything that was submitted can be taken.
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

    private bool PrepareJpeg(int width, int height)
    {
        if (_pictures is not null && width == _jpegWidth && height == _jpegHeight)
        {
            return true;
        }

        nint format;

        if (CMVideoFormatDescriptionCreate(0, Jpeg, width, height, 0, &format) != 0)
        {
            return false;
        }

        _pictures?.Dispose();
        _pictures = new ApplePictureDecoder(format, ApplePictureDecoder.VideoRange420);
        _jpegWidth = width;
        _jpegHeight = height;
        return true;
    }

    private bool Prepare(int width, int height)
    {
        if (_session != 0 && width == _width && height == _height)
        {
            return true;
        }

        Close();
        nint session;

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
        Set("kVTCompressionPropertyKey_YCbCrMatrix", AppleColors.Matrix);
        Set("kVTCompressionPropertyKey_ColorPrimaries", AppleColors.Primaries);
        Set("kVTCompressionPropertyKey_TransferFunction", AppleColors.Transfer);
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

    // Frames come in the order they were submitted, one at a time.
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
                // The ones after it need what is missing now.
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

    // The two sets that a decoder needs before anything else.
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
