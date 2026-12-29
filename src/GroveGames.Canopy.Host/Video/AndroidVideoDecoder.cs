using GroveGames.Canopy.Host.Games;
using static GroveGames.Canopy.Host.Video.AndroidMedia;

namespace GroveGames.Canopy.Host.Video;

internal sealed unsafe class AndroidVideoDecoder : IVideoDecoder
{
    private const int FlexibleColors = 0x7F420888;
    private const nint TryLater = -1;
    private const nint FormatChanged = -2;
    private const nint BuffersChanged = -3;
    private const long InputWait = 50_000;
    private const long OutputWait = 20_000;
    private const int FrameTime = 16_667;

    private readonly FrameBuffer _pictures;
    private readonly Action _decoded;
    private readonly AutoResetEvent _hasWork;
    private byte[] _sequence;
    private byte[] _parameters;
    private byte[] _picture;
    private byte[] _colors;
    private Thread? _thread;
    private nint _codec;
    private ulong _time;
    private int _width;
    private int _height;
    private AndroidPicture _layout;
    private int _waiting;
    private volatile bool _isClosing;
    private volatile bool _hasFailed;
    private bool _disposed;

    public AndroidVideoDecoder(FrameBuffer pictures, Action decoded)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(decoded);

        _pictures = pictures;
        _decoded = decoded;
        _hasWork = new AutoResetEvent(false);
        _sequence = [];
        _parameters = [];
        _picture = [];
        _colors = [];
    }

    public bool TryDecode(ReadOnlySpan<byte> frame)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_hasFailed || !TryKeepParameters(frame) || (_codec == 0 && !TryOpen()) || !TrySend(frame))
        {
            Close();
            return false;
        }

        Interlocked.Increment(ref _waiting);
        _hasWork.Set();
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
        _hasWork.Dispose();
    }

    private bool TryKeepParameters(ReadOnlySpan<byte> frame)
    {
        if (!VideoStream.IsStart(frame))
        {
            return _codec != 0;
        }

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
            }
        }

        return true;
    }

    private void Keep(ref byte[] known, ReadOnlySpan<byte> part)
    {
        if (known.Length != part.Length + VideoStream.StartCodeSize || !part.SequenceEqual(known.AsSpan(VideoStream.StartCodeSize)))
        {
            known = [0, 0, 0, 1, .. part];
            Close();
        }
    }

    private bool TryOpen()
    {
        if (_sequence.Length == 0 || _parameters.Length == 0 || !VideoSize.TryRead(_sequence.AsSpan(VideoStream.StartCodeSize), out _width, out _height))
        {
            return false;
        }

        _codec = AMediaCodec_createDecoderByType("video/avc");

        if (_codec == 0)
        {
            return false;
        }

        var format = AMediaFormat_new();
        AMediaFormat_setString(format, "mime", "video/avc");
        AMediaFormat_setInt32(format, "width", _width);
        AMediaFormat_setInt32(format, "height", _height);
        AMediaFormat_setInt32(format, "color-format", FlexibleColors);
        AMediaFormat_setInt32(format, "max-input-size", Math.Max(_width * _height, 1 << 20));
        AMediaFormat_setInt32(format, "low-latency", 1);
        AMediaFormat_setInt32(format, "priority", 0);

        fixed (byte* sequence = _sequence, parameters = _parameters)
        {
            AMediaFormat_setBuffer(format, "csd-0", sequence, (nuint)_sequence.Length);
            AMediaFormat_setBuffer(format, "csd-1", parameters, (nuint)_parameters.Length);
        }

        var result = AMediaCodec_configure(_codec, format, 0, 0, 0);
        _ = AMediaFormat_delete(format);

        if (result != 0 || AMediaCodec_start(_codec) != 0)
        {
            _ = AMediaCodec_delete(_codec);
            _codec = 0;
            return false;
        }

        _layout = default;
        _waiting = 0;
        _isClosing = false;
        _thread = new Thread(Receive) { IsBackground = true, Name = "Video" };
        _thread.Start();
        return true;
    }

    private bool TrySend(ReadOnlySpan<byte> frame)
    {
        var index = AMediaCodec_dequeueInputBuffer(_codec, InputWait);

        if (index < 0)
        {
            return false;
        }

        nuint size;
        var buffer = AMediaCodec_getInputBuffer(_codec, (nuint)index, &size);

        if (buffer is null || size < (nuint)frame.Length)
        {
            return false;
        }

        frame.CopyTo(new Span<byte>(buffer, frame.Length));
        _time += FrameTime;
        return AMediaCodec_queueInputBuffer(_codec, (nuint)index, 0, (nuint)frame.Length, _time, 0) == 0;
    }

    private void Receive()
    {
        while (!_isClosing)
        {
            if (Volatile.Read(ref _waiting) <= 0)
            {
                _hasWork.WaitOne();
                continue;
            }

            AndroidBufferInfo info;
            var index = AMediaCodec_dequeueOutputBuffer(_codec, &info, OutputWait);

            if (index >= 0)
            {
                Interlocked.Decrement(ref _waiting);
                var isShown = info.Size == 0 || TryShow((nuint)index, info);
                _hasFailed = AMediaCodec_releaseOutputBuffer(_codec, (nuint)index, false) != 0 || !isShown;
            }
            else if (index == FormatChanged)
            {
                _hasFailed = !TryReadFormat();
            }
            else
            {
                _hasFailed = index is not (TryLater or BuffersChanged);
            }

            if (_hasFailed)
            {
                return;
            }
        }
    }

    private bool TryReadFormat()
    {
        var format = AMediaCodec_getOutputFormat(_codec);
        void* image;
        nuint size;
        var isKnown = AMediaFormat_getBuffer(format, "image-data", &image, &size) && AndroidPicture.TryRead(new ReadOnlySpan<byte>(image, (int)size), _width, _height, out _layout);

        if (!isKnown)
        {
            var stride = AMediaFormat_getInt32(format, "stride", out var bytes) && bytes > 0 ? bytes : _width;
            var rows = AMediaFormat_getInt32(format, "slice-height", out var lines) && lines > 0 ? lines : _height;
            isKnown = AMediaFormat_getInt32(format, "color-format", out var colors) && AndroidPicture.TryCreate(colors, stride, rows, _width, _height, out _layout);
        }

        _ = AMediaFormat_delete(format);
        return isKnown;
    }

    private bool TryShow(nuint index, AndroidBufferInfo info)
    {
        nuint size;
        var data = AMediaCodec_getOutputBuffer(_codec, index, &size);

        if (data is null || !_layout.Fits((long)size - info.Offset))
        {
            return false;
        }

        var length = RawPicture.GetLength(_width, _height);

        if (_picture.Length < length)
        {
            _picture = new byte[length];
        }

        RawPicture.WriteHeader(_picture, _width, _height);

        fixed (byte* target = &_picture[RawPicture.HeaderSize])
        {
            _layout.ToBgra(data + info.Offset, ref _colors, target);
        }

        _pictures.Trade(ref _picture, length);
        _decoded();
        return true;
    }

    private void Close()
    {
        if (_codec == 0)
        {
            _hasFailed = false;
            return;
        }

        _isClosing = true;
        _hasWork.Set();
        _thread?.Join();
        _thread = null;
        _ = AMediaCodec_stop(_codec);
        _ = AMediaCodec_delete(_codec);
        _codec = 0;
        _hasFailed = false;
    }
}
