using System.Runtime.InteropServices;

namespace GroveGames.Canopy.Host.Games;

// The wire format: 24 little-endian bytes. The Unity package and its plugin declare the same layout.
[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal readonly struct GameMessage
{
    public const int Size = 24;

    private readonly GameMessageKind _kind;
    private readonly uint _a;
    private readonly uint _b;
    private readonly uint _c;
    private readonly float _x;
    private readonly float _y;

    public GameMessageKind Kind => _kind;
    public uint A => _a;
    public uint B => _b;
    public uint C => _c;
    public float X => _x;
    public float Y => _y;

    public GameMessage(GameMessageKind kind, uint a, uint b, uint c, float x, float y)
    {
        _kind = kind;
        _a = a;
        _b = b;
        _c = c;
        _x = x;
        _y = y;
    }
}
