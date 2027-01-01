namespace GroveGames.Canopy.Host.Video;

internal sealed class Bzip2Table
{
    private const int MaxLength = 20;

    private readonly int[] _limits;
    private readonly int[] _starts;
    private readonly int[] _symbols;

    public Bzip2Table(ReadOnlySpan<byte> lengths)
    {
        _limits = new int[MaxLength + 1];
        _starts = new int[MaxLength + 1];
        _symbols = new int[lengths.Length];
        var code = 0;
        var used = 0;

        for (var length = 1; length <= MaxLength; length++)
        {
            _starts[length] = used - code;

            for (var symbol = 0; symbol < lengths.Length; symbol++)
            {
                if (lengths[symbol] == length)
                {
                    _symbols[used++] = symbol;
                    code++;
                }
            }

            _limits[length] = code;
            code <<= 1;
        }
    }

    public int Read(Bzip2Bits bits)
    {
        ArgumentNullException.ThrowIfNull(bits);

        var code = 0;

        for (var length = 1; length <= MaxLength; length++)
        {
            code = (code << 1) | bits.Read(1);

            if (code < _limits[length])
            {
                return _symbols[_starts[length] + code];
            }
        }

        throw new InvalidDataException("The archive is damaged.");
    }
}
