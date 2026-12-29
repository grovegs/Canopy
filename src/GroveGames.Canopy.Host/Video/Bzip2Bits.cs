namespace GroveGames.Canopy.Host.Video;

internal sealed class Bzip2Bits
{
    private readonly byte[] _data;
    private int _index;
    private ulong _bits;
    private int _count;

    public Bzip2Bits(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        _data = data;
    }

    public int Read(int count)
    {
        while (_count < count)
        {
            if (_index >= _data.Length)
            {
                throw new InvalidDataException("The archive ends too early.");
            }

            _bits = (_bits << 8) | _data[_index++];
            _count += 8;
        }

        _count -= count;
        return (int)((_bits >> _count) & ((1UL << count) - 1));
    }
}
