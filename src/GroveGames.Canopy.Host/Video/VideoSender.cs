namespace GroveGames.Canopy.Host.Video;

internal sealed class VideoSender : IDisposable
{
    private readonly TimeProvider _timeProvider;
    private readonly VideoPace _pace;
    private readonly IVideoEncoder _encoder;
    private readonly Lock _lock;
    private readonly long _start;
    private long _lastTime;
    private volatile bool _needsKeyFrame;
    private bool _disposed;

    public bool CanSubmit => _encoder.CanSubmit && _pace.CanSend;

    public VideoSender(TimeProvider timeProvider, Action encoded)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _timeProvider = timeProvider;
        _pace = new VideoPace(timeProvider);
        _encoder = VideoCodec.CreateEncoder(VideoPace.FirstBitRate, encoded);
        _lock = new Lock();
        _start = timeProvider.GetTimestamp();
        _lastTime = -1;
    }

    public bool TryTake(ref byte[] buffer, out int length)
    {
        return _encoder.TryTake(ref buffer, out length);
    }

    public bool TrySubmit(ReadOnlySpan<byte> frame)
    {
        lock (_lock)
        {
            return !_disposed && _encoder.TrySubmit(frame, Prepare());
        }
    }

    public bool TrySubmit(nint picture)
    {
        lock (_lock)
        {
            return !_disposed && _encoder.TrySubmit(picture, Prepare());
        }
    }

    public void OnSent()
    {
        _pace.OnSent();
    }

    public void OnReceived()
    {
        _pace.OnReceived();
    }

    public void Restart()
    {
        _needsKeyFrame = true;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (!_disposed)
            {
                _disposed = true;
                _encoder.Dispose();
            }
        }
    }

    private long Prepare()
    {
        if (_needsKeyFrame)
        {
            _needsKeyFrame = false;
            _encoder.RequestKeyFrame();
        }

        if (_encoder.BitRate != _pace.BitRate)
        {
            _encoder.SetBitRate(_pace.BitRate);
        }

        _lastTime = Math.Max(_lastTime + 1, (long)_timeProvider.GetElapsedTime(_start).TotalMilliseconds);
        return _lastTime;
    }
}
