namespace GroveGames.Canopy.Host.Video;

internal ref struct VideoBits
{
    private readonly ReadOnlySpan<byte> _data;
    private int _index;
    private int _bit;
    private int _zeros;
    private int _count;
    private bool _isBroken;

    public readonly int Count => _count;
    public readonly bool IsBroken => _isBroken;

    public VideoBits(ReadOnlySpan<byte> data)
    {
        _data = data;
        _index = 0;
        _bit = 7;
        _zeros = 0;
        _count = 0;
        _isBroken = data.IsEmpty;
    }

    public int Read(int count)
    {
        var value = 0;

        for (var i = 0; i < count; i++)
        {
            value = (value << 1) | ReadBit();
        }

        return value;
    }

    // Exp-Golomb code: as many zeros as there are bits after the first one.
    public int ReadNumber()
    {
        var zeros = 0;

        while (!_isBroken && ReadBit() == 0)
        {
            if (++zeros > 30)
            {
                _isBroken = true;
            }
        }

        return _isBroken ? 0 : (1 << zeros) - 1 + Read(zeros);
    }

    public int ReadSigned()
    {
        var number = ReadNumber();
        return (number & 1) == 0 ? -(number / 2) : (number + 1) / 2;
    }

    private int ReadBit()
    {
        if (_index >= _data.Length)
        {
            _isBroken = true;
            return 0;
        }

        var value = (_data[_index] >> _bit) & 1;
        _count++;

        if (--_bit < 0)
        {
            _bit = 7;
            _zeros = _data[_index] == 0 ? _zeros + 1 : 0;
            _index++;

            // After two zeros the stream has a 3 that is not data.
            if (_zeros == 2 && _index < _data.Length && _data[_index] == 3)
            {
                _index++;
                _zeros = 0;
            }
        }

        return value;
    }
}
