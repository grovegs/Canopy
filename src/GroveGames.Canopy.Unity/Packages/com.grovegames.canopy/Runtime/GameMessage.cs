using System.Runtime.InteropServices;

namespace GroveGames.Canopy.Unity
{
    // The same 24 bytes as GameMessage in GroveGames.Canopy.Host.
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
        public float X => _x;
        public float Y => _y;

        public GameMessage(GameMessageKind kind)
        {
            _kind = kind;
            _a = 0;
            _b = 0;
            _c = 0;
            _x = 0;
            _y = 0;
        }
    }
}
