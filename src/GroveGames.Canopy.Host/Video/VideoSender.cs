namespace GroveGames.Canopy.Host.Video;

// The video of one game for one device. A frame is encoded only when it leaves at once,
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

    public bool CanSend => _pace.CanSend;

    public VideoSender(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _timeProvider = timeProvider;
        _pace = new VideoPace(timeProvider);
        _encoder = new AppleVideoEncoder(VideoPace.FirstBitRate);
        _lock = new Lock();
        _start = timeProvider.GetTimestamp();
        _lastTime = -1;
    }

    // The frame is valid until the next call.
    public bool TryEncode(ReadOnlySpan<byte> jpeg, out ReadOnlyMemory<byte> frame)
    {
        frame = default;

        // The tab can close while its last frame is being encoded.
        lock (_lock)
        {
            if (_disposed)
            {
                return false;
            }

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
            return _encoder.TryEncode(jpeg, _lastTime, out frame);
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
}
