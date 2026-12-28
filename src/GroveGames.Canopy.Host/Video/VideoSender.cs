namespace GroveGames.Canopy.Host.Video;

// The video of one game for one device. A frame is encoded only when there is room for it on the way,
// because every frame needs the ones before it, and one that is left out later would break the rest.
internal sealed class VideoSender : IDisposable
{
    private readonly TimeProvider _timeProvider;
    private readonly VideoPace _pace;
    private readonly AppleVideoEncoder _encoder;
    private readonly Lock _lock;
    private readonly long _start;
    private long _lastTime;
    private volatile bool _needsKeyFrame;
    private bool _disposed;

    // Whether to hand over the next frame.
    public bool CanSubmit => _encoder.CanSubmit && _pace.CanSend;

    // The action comes from any thread when a frame can be taken.
    public VideoSender(TimeProvider timeProvider, Action encoded)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _timeProvider = timeProvider;
        _pace = new VideoPace(timeProvider);
        _encoder = new AppleVideoEncoder(VideoPace.FirstBitRate, encoded);
        _lock = new Lock();
        _start = timeProvider.GetTimestamp();
        _lastTime = -1;
    }

    public bool TryTake(ref byte[] buffer, out int length)
    {
        return _encoder.TryTake(ref buffer, out length);
    }

    public bool TrySubmit(ReadOnlySpan<byte> jpeg)
    {
        // The tab can close while its last frame is being encoded.
        lock (_lock)
        {
            return !_disposed && _encoder.TrySubmit(jpeg, Prepare());
        }
    }

    // Takes a pixel buffer.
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

    // The device could not go on with what it has.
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

    // Returns the time of the next frame.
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
