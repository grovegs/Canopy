using System.Runtime.InteropServices;

namespace GroveGames.Canopy.Host.Games;

// CMTime of Core Media.
[StructLayout(LayoutKind.Sequential)]
internal readonly struct MediaTime
{
    private readonly long _value;
    private readonly int _scale;
    private readonly uint _flags;
    private readonly long _epoch;

    public MediaTime(long value, int scale, uint flags)
    {
        _value = value;
        _scale = scale;
        _flags = flags;
        _epoch = 0;
    }
}
