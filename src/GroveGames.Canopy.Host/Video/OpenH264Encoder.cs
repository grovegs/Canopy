namespace GroveGames.Canopy.Host.Video;

// Two frames are read at once, and encoded in their order.
internal sealed class OpenH264Encoder : IVideoEncoder
{
    private readonly Action _encoded;
    private readonly Lock _lock;
    private readonly Lock _encodeLock;
    private readonly VideoSlot[] _slots;
    private OpenH264Session? _session;
    private int _submit;
    private int _encode;
    private int _take;
    private int _bitRate;
    private int _sessionBitRate;
    private volatile bool _needsKeyFrame;
    private volatile bool _disposed;

    public int BitRate => _bitRate;

    public bool CanSubmit
    {
        get
        {
            lock (_lock)
            {
                return _slots[_submit].State == VideoSlotState.Free;
            }
        }
    }

    public OpenH264Encoder(int bitRate, Action encoded)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);
        ArgumentNullException.ThrowIfNull(encoded);

        _bitRate = bitRate;
        _encoded = encoded;
        _lock = new Lock();
        _encodeLock = new Lock();
        _slots = [new VideoSlot(this), new VideoSlot(this)];
    }

    public void SetBitRate(int bitRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitRate);

        Volatile.Write(ref _bitRate, bitRate);
    }

    public void RequestKeyFrame()
    {
        _needsKeyFrame = true;
    }

    public bool TrySubmit(ReadOnlySpan<byte> jpeg, long time)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_lock)
        {
            if (jpeg.IsEmpty || _slots[_submit].State != VideoSlotState.Free)
            {
                return false;
            }

            _slots[_submit].Start(jpeg, time);
            _submit = Next(_submit);
            return true;
        }
    }

    public bool TrySubmit(nint picture, long time)
    {
        return false;
    }

    public bool TryTake(ref byte[] buffer, out int length)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        length = 0;

        lock (_lock)
        {
            for (var i = 0; i < _slots.Length; i++)
            {
                var slot = _slots[_take];

                if (slot.State == VideoSlotState.Encoded)
                {
                    length = slot.Take(ref buffer);
                    _take = Next(_take);
                    return true;
                }

                if (slot.State != VideoSlotState.Failed)
                {
                    return false;
                }

                slot.Clear();
                _take = Next(_take);
            }
        }

        return false;
    }

    public void Dispose()
    {
        _disposed = true;

        lock (_encodeLock)
        {
            _session?.Dispose();
            _session = null;
        }
    }

    internal void OnRead(VideoSlot slot, bool isRead)
    {
        lock (_lock)
        {
            slot.SetRead(isRead);
        }

        lock (_encodeLock)
        {
            while (TryStart(out var next))
            {
                Encode(next);
                _encode = Next(_encode);
            }
        }

        if (!_disposed)
        {
            _encoded();
        }
    }

    private int Next(int index)
    {
        return (index + 1) % _slots.Length;
    }

    private bool TryStart(out VideoSlot slot)
    {
        slot = _slots[_encode];

        lock (_lock)
        {
            while (slot.State == VideoSlotState.Failed && !slot.IsPassed)
            {
                slot.Pass();
                _encode = Next(_encode);
                slot = _slots[_encode];
            }

            return !_disposed && slot.State == VideoSlotState.Read;
        }
    }

    private void Encode(VideoSlot slot)
    {
        if (_session is null || _session.Width != slot.Width || _session.Height != slot.Height)
        {
            _session?.Dispose();
            _sessionBitRate = Volatile.Read(ref _bitRate);
            _session = new OpenH264Session(slot.Width, slot.Height, _sessionBitRate);
            _needsKeyFrame = false;
        }

        if (!_session.IsOpen)
        {
            Finish(slot, 0);
            return;
        }

        if (_sessionBitRate != Volatile.Read(ref _bitRate))
        {
            _sessionBitRate = Volatile.Read(ref _bitRate);
            _session.SetBitRate(_sessionBitRate);
        }

        var isKeyFrame = _needsKeyFrame;
        _needsKeyFrame = false;
        Finish(slot, slot.Encode(_session, isKeyFrame));
    }

    private void Finish(VideoSlot slot, int length)
    {
        if (length == 0)
        {
            _needsKeyFrame = true;
        }

        lock (_lock)
        {
            slot.SetEncoded(length);
        }
    }
}
