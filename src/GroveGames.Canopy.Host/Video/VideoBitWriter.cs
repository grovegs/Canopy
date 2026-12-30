namespace GroveGames.Canopy.Host.Video;

internal ref struct VideoBitWriter
{
    private readonly Span<byte> _target;
    private int _length;
    private int _value;
    private int _bits;
    private int _zeros;

    public VideoBitWriter(Span<byte> target)
    {
        _target = target;
        _length = 0;
        _value = 0;
        _bits = 0;
        _zeros = 0;
    }

    public void Write(int value, int count)
    {
        for (var i = count - 1; i >= 0; i--)
        {
            _value = (_value << 1) | ((value >> i) & 1);

            if (++_bits == 8)
            {
                WriteByte((byte)_value);
                _value = 0;
                _bits = 0;
            }
        }
    }

    public void WriteNumber(int number)
    {
        var bits = 32 - int.LeadingZeroCount(number + 1);
        Write(0, bits - 1);
        Write(number + 1, bits);
    }

    public int Finish()
    {
        Write(1, 1);

        while (_bits != 0)
        {
            Write(0, 1);
        }

        return _length;
    }

    // After two zeros a small byte would look like the start of a part, so a 3 goes in between.
    private void WriteByte(byte value)
    {
        if (_zeros == 2 && value <= 3)
        {
            _target[_length++] = 3;
            _zeros = 0;
        }

        _target[_length++] = value;
        _zeros = value == 0 ? _zeros + 1 : 0;
    }
}
