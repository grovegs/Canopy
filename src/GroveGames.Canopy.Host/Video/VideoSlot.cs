namespace GroveGames.Canopy.Host.Video;

internal sealed unsafe class VideoSlot : IThreadPoolWorkItem
{
    private const int MinSide = 16;

    private readonly OpenH264Encoder _encoder;
    private byte[] _picture;
    private byte[] _frame;
    private int _frameLength;
    private int _width;
    private int _height;
    private long _time;
    private VideoSlotState _state;

    public VideoSlotState State => _state;
    public int Width => _width;
    public int Height => _height;

    public VideoSlot(OpenH264Encoder encoder)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        _encoder = encoder;
        _picture = [];
        _frame = [];
    }

    // The library takes the light, U and V one after the other. An odd last row or column is left out.
    public bool TryStart(ReadOnlySpan<byte> frame, long time)
    {
        if (!Nv12Picture.TryRead(frame, out var width, out var height, out var stride) || width < MinSide || height < MinSide)
        {
            return false;
        }

        _width = width & ~1;
        _height = height & ~1;
        var size = _width * _height;

        if (_picture.Length < size * 3 / 2)
        {
            _picture = new byte[size * 3 / 2];
        }

        var picture = frame[Nv12Picture.HeaderSize..];

        for (var y = 0; y < _height; y++)
        {
            picture.Slice(y * stride, _width).CopyTo(_picture.AsSpan(y * _width));
        }

        fixed (byte* source = picture[(height * stride)..], target = &_picture[size])
        {
            for (var y = 0; y < _height / 2; y++)
            {
                VideoColors.Split(source + (nint)y * stride, target + y * (_width / 2), target + size / 4 + y * (_width / 2), _width / 2);
            }
        }

        _time = time;
        _state = VideoSlotState.Waiting;
        ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
        return true;
    }

    public int Encode(OpenH264Session session, bool isKeyFrame)
    {
        ArgumentNullException.ThrowIfNull(session);

        return session.Encode(_picture, _time, isKeyFrame, ref _frame);
    }

    public void SetEncoded(int length)
    {
        _frameLength = length;
        _state = length > 0 ? VideoSlotState.Encoded : VideoSlotState.Failed;
    }

    public int Take(ref byte[] buffer)
    {
        (_frame, buffer) = (buffer, _frame);
        _state = VideoSlotState.Free;
        return _frameLength;
    }

    public void Clear()
    {
        _state = VideoSlotState.Free;
    }

    void IThreadPoolWorkItem.Execute()
    {
        _encoder.EncodeWaiting();
    }
}
