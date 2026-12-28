using System.Runtime.InteropServices;

namespace GroveGames.Canopy.Host.Video;

[StructLayout(LayoutKind.Sequential)]
internal readonly struct DecompressionCallback
{
    private readonly nint _function;
    private readonly nint _context;

    public nint Function => _function;
    public nint Context => _context;

    public DecompressionCallback(nint function, nint context)
    {
        _function = function;
        _context = context;
    }
}
