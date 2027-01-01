namespace GroveGames.Canopy.Host.Games;

internal sealed class FrameBuffer
{
    private readonly Lock _lock;
    private byte[] _frame;
    private int _length;

    public bool HasFrame
    {
        get
        {
            lock (_lock)
            {
                return _length > 0;
            }
        }
    }

    public FrameBuffer()
    {
        _lock = new Lock();
        _frame = [];
    }

    public void Write(ReadOnlySpan<byte> frame)
    {
        lock (_lock)
        {
            if (_frame.Length < frame.Length)
            {
                _frame = new byte[frame.Length * 2];
            }

            frame.CopyTo(_frame);
            _length = frame.Length;
        }
    }

    public void Trade(ref byte[] frame, int length)
    {
        ArgumentNullException.ThrowIfNull(frame);

        lock (_lock)
        {
            (_frame, frame) = (frame, _frame);
            _length = length;
        }
    }

    public bool TryTake(ref byte[] buffer, out int length)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        lock (_lock)
        {
            length = _length;

            if (length == 0)
            {
                return false;
            }

            (buffer, _frame) = (_frame, buffer);
            _length = 0;
            return true;
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _length = 0;
        }
    }
}
