using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace GameViewSpike;

[StructLayout(LayoutKind.Sequential)]
internal struct Message
{
    public uint Kind, A;
    public ulong B;
    public uint C, D, E, F;
}

/// <summary>Host side of the Unity connection. Knows nothing about Avalonia.</summary>
internal sealed class GameLink : IDisposable
{
    public const string SocketPath = "/tmp/canopy-gameview.sock";
    private readonly Socket _listener;
    private readonly Lock _sendLock = new();
    private Socket? _client;

    public GameLink()
    {
        if (Mac.ListenForSurfaces() is not 0 and var error)
        {
            throw new InvalidOperationException($"Mach service unavailable ({error}). Is another copy running?");
        }

        File.Delete(SocketPath);
        _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        _listener.Bind(new UnixDomainSocketEndPoint(SocketPath));
        File.SetUnixFileMode(SocketPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        _listener.Listen(1);
        new Thread(Loop) { IsBackground = true, Name = "Game link" }.Start();
    }

    /// <summary>Width, height and the three IOSurfaceRefs.</summary>
    public event Action<int, int, nint[]>? SurfacesChanged;

    /// <summary>Slot and frame number. The GPU has finished writing the slot.</summary>
    public event Action<int, ulong>? FrameReady;

    public void SendPointer(uint phase, double x, double y) => Send(new Message
    {
        Kind = 10,
        A = phase,
        C = BitConverter.SingleToUInt32Bits((float)x),
        D = BitConverter.SingleToUInt32Bits((float)y),
    });

    public void Release(int slot) => Send(new Message { Kind = 11, A = (uint)slot });

    public void StartBenchmark() => Send(new Message { Kind = 12 });

    public void QuitEditor() => Send(new Message { Kind = 13 });

    public void Dispose()
    {
        _listener.Dispose();
        _client?.Dispose();
        File.Delete(SocketPath);
    }

    private void Send(Message message)
    {
        lock (_sendLock)
        {
            try
            {
                _client?.Send(MemoryMarshal.AsBytes(new ReadOnlySpan<Message>(in message)));
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
            {
            }
        }
    }

    private void Loop()
    {
        var buffer = new byte[32];
        while (true)
        {
            try
            {
                using var client = _listener.Accept();
                _client = client;
                while (true)
                {
                    for (var read = 0; read < buffer.Length;)
                    {
                        var count = client.Receive(buffer.AsSpan(read));
                        if (count == 0)
                        {
                            throw new SocketException();
                        }

                        read += count;
                    }

                    var m = MemoryMarshal.Read<Message>(buffer);
                    if (m.Kind == 1)
                    {
                        if (Mac.ReceiveSurfaces() is { } surfaces)
                        {
                            SurfacesChanged?.Invoke((int)m.A, (int)m.C, surfaces);
                        }
                    }
                    else if (m.Kind == 2)
                    {
                        FrameReady?.Invoke((int)m.A, m.B);
                    }
                }
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                if (!File.Exists(SocketPath))
                {
                    return;
                }
            }
        }
    }
}
