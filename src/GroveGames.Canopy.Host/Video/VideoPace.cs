namespace GroveGames.Canopy.Host.Video;

// Decides from how long frames take to arrive when the next one may leave and how large it may be.
// A connection that is full does not get slower. Frames only wait longer in it, and that shows first.
internal sealed class VideoPace
{
    public const int FirstBitRate = 6_000_000;
    public const int MinBitRate = 1_000_000;
    public const int MaxBitRate = 20_000_000;
    private const int MaxFramesOnTheWay = 16;
    private static readonly TimeSpan s_maxWait = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan s_full = TimeSpan.FromMilliseconds(80);
    private static readonly TimeSpan s_free = TimeSpan.FromMilliseconds(30);
    private static readonly TimeSpan s_cutPause = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan s_growPause = TimeSpan.FromSeconds(1);

    // The way can become longer, so the shortest time is found again now and then.
    private static readonly TimeSpan s_period = TimeSpan.FromSeconds(30);

    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock;
    private readonly long[] _sentAt;
    private int _first;
    private int _count;
    private int _bitRate;
    private long _changedAt;
    private long _periodAt;
    private TimeSpan _shortest;
    private TimeSpan _nextShortest;

    // In bits per second.
    public int BitRate => Volatile.Read(ref _bitRate);

    public bool CanSend
    {
        get
        {
            lock (_lock)
            {
                return _count == 0 || (_count < MaxFramesOnTheWay && (_shortest == TimeSpan.MaxValue ? _count < 3 : _timeProvider.GetElapsedTime(_sentAt[_first]) < _shortest + s_maxWait));
            }
        }
    }

    public VideoPace(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _timeProvider = timeProvider;
        _lock = new Lock();
        _sentAt = new long[MaxFramesOnTheWay];
        _bitRate = FirstBitRate;
        _changedAt = timeProvider.GetTimestamp();
        _periodAt = _changedAt;
        _shortest = TimeSpan.MaxValue;
        _nextShortest = TimeSpan.MaxValue;
    }

    public void OnSent()
    {
        lock (_lock)
        {
            if (_count < MaxFramesOnTheWay)
            {
                _sentAt[(_first + _count++) % MaxFramesOnTheWay] = _timeProvider.GetTimestamp();
            }
        }
    }

    public void OnReceived()
    {
        lock (_lock)
        {
            if (_count == 0)
            {
                return;
            }

            var time = _timeProvider.GetElapsedTime(_sentAt[_first]);
            _first = (_first + 1) % MaxFramesOnTheWay;
            _count--;
            Learn(time);
            var sinceChange = _timeProvider.GetElapsedTime(_changedAt);

            if (time > _shortest + s_full && sinceChange > s_cutPause)
            {
                Change(Math.Max(MinBitRate, _bitRate / 5 * 4));
            }
            else if (time < _shortest + s_free && sinceChange > s_growPause)
            {
                Change(Math.Min(MaxBitRate, _bitRate / 100 * 115));
            }
        }
    }

    private void Learn(TimeSpan time)
    {
        if (_timeProvider.GetElapsedTime(_periodAt) > s_period)
        {
            _periodAt = _timeProvider.GetTimestamp();
            _shortest = _nextShortest;
            _nextShortest = TimeSpan.MaxValue;
        }

        _shortest = time < _shortest ? time : _shortest;
        _nextShortest = time < _nextShortest ? time : _nextShortest;
    }

    private void Change(int bitRate)
    {
        Volatile.Write(ref _bitRate, bitRate);
        _changedAt = _timeProvider.GetTimestamp();
    }
}
