namespace GroveGames.Canopy.Host.Video;

internal sealed class VideoSlot : IThreadPoolWorkItem
{
    private const int MinSide = 16;

    private readonly VideoEncoder _encoder;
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

    public VideoSlot(VideoEncoder encoder)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        _encoder = encoder;
        _picture = [];
        _frame = [];
    }

    // An odd last row or column is left out.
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

        for (var y = 0; y < _height * 3 / 2; y++)
        {
            picture.Slice((y < _height ? y : y - _height + height) * stride, _width).CopyTo(_picture.AsSpan(y * _width));
        }

        _time = time;
        _state = VideoSlotState.Waiting;
        ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
        return true;
    }

    public int Encode(IVideoSession session, bool isKeyFrame)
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
