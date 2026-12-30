using System.Runtime.InteropServices;

namespace GroveGames.Canopy.Host.Video;

[StructLayout(LayoutKind.Sequential)]
internal readonly struct AndroidBufferInfo
{
    private readonly int _offset;
    private readonly int _size;
    private readonly long _time;
    private readonly uint _flags;

    public int Offset => _offset;
    public int Size => _size;
}
