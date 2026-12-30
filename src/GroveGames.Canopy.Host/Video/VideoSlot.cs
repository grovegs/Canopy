namespace GroveGames.Canopy.Host.Video;

internal sealed class VideoSlot : IThreadPoolWorkItem
{
    private readonly OpenH264Encoder _encoder;
    private byte[] _jpeg;
    private byte[] _pixels;
    private byte[] _picture;
    private byte[] _frame;
    private int _jpegLength;
    private int _frameLength;
    private int _width;
    private int _height;
    private long _time;
    private VideoSlotState _state;
    private bool _isPassed;

    public VideoSlotState State => _state;
    public int Width => _width;
    public int Height => _height;
    public bool IsPassed => _isPassed;

    public VideoSlot(OpenH264Encoder encoder)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        _encoder = encoder;
        _jpeg = [];
        _pixels = [];
        _picture = [];
        _frame = [];
    }

    public void Start(ReadOnlySpan<byte> jpeg, long time)
    {
        if (_jpeg.Length < jpeg.Length)
        {
            _jpeg = new byte[jpeg.Length * 2];
        }

        jpeg.CopyTo(_jpeg);
        _jpegLength = jpeg.Length;
        _time = time;
        _state = VideoSlotState.Reading;
        ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
    }

    public void SetRead(bool isRead)
    {
        _isPassed = false;
        _state = isRead ? VideoSlotState.Read : VideoSlotState.Failed;
    }

    // A picture that could not be read has its turn without being encoded.
    public void Pass()
    {
        _isPassed = true;
    }

    public int Encode(OpenH264Session session, bool isKeyFrame)
    {
        ArgumentNullException.ThrowIfNull(session);

        return session.Encode(_picture, _time, isKeyFrame, ref _frame);
    }

    public void SetEncoded(int length)
    {
        _frameLength = length;
        _isPassed = true;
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
        _encoder.OnRead(this, JpegPicture.TryRead(_jpeg.AsSpan(0, _jpegLength), ref _pixels, ref _picture, out _width, out _height));
    }
}
