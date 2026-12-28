using System.Net.Sockets;

namespace GroveGames.Canopy.Host.Engines.Godot;

internal static class SocketExtensions
{
    public static bool TryReceiveAll(this Socket socket, Span<byte> buffer)
    {
        while (!buffer.IsEmpty)
        {
            var count = socket.Receive(buffer);

            if (count == 0)
            {
                return false;
            }

            buffer = buffer[count..];
        }

        return true;
    }
}
