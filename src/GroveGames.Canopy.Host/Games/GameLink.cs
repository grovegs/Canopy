using System.Net.Sockets;
using System.Runtime.InteropServices;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Games;

// Waits for the running game of one project on a local socket. Events are raised on the link's own thread.
public sealed class GameLink : IDisposable
{
    public const int SlotCount = 3;
    private const int MaxSize = 16384;
    private const int SendTimeout = 100;
    private static readonly TimeSpan s_surfaceTimeout = TimeSpan.FromSeconds(1);

    private readonly string _socketPath;
    private readonly ISurfacePort _surfaces;
    private readonly Socket _listener;
    private readonly Lock _sendLock;
    private readonly Thread _thread;
    private readonly CancellationTokenSource _disposeSource;
    private readonly Lock _slotLock;
    private readonly int[] _users;
    private readonly bool[] _held;
    private Socket? _client;
    private int _watchers;
    private volatile int _disposed;

    // Whoever keeps the surfaces or a frame longer than the event retains it, and releases it later.
    public event Action<GameSurfaces>? SurfacesReceived;
    public event Action<int>? FrameReady;
    public event Action? Disconnected;

    public GameLink(string socketPath, ISurfacePort surfaces)
    {
        ArgumentException.ThrowIfNullOrEmpty(socketPath);
        ArgumentNullException.ThrowIfNull(surfaces);

        _socketPath = socketPath;
        _surfaces = surfaces;
        _sendLock = new Lock();
        _slotLock = new Lock();
        _users = new int[SlotCount];
        _held = new bool[SlotCount];
        _disposeSource = new CancellationTokenSource();
        PrivateFiles.CreateDirectory(Path.GetDirectoryName(socketPath)!);
        File.Delete(socketPath);
        _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        _listener.Bind(new UnixDomainSocketEndPoint(socketPath));
        _listener.Listen(1);
        _thread = new Thread(Run) { IsBackground = true, Name = "Game link" };
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed == 1, this);

        _thread.Start();
    }

    // A game that gets no surface back has none to draw into, so it stops copying frames nobody sees.
    public void SetWatched(bool isWatched)
    {
        lock (_slotLock)
        {
            _watchers += isWatched ? 1 : -1;

            for (var slot = 0; slot < SlotCount && _watchers > 0; slot++)
            {
                if (_held[slot])
                {
                    _held[slot] = false;
                    SendRelease(slot);
                }
            }
        }
    }

    public void Retain(int slot)
    {
        lock (_slotLock)
        {
            _users[slot]++;
        }
    }

    public void Release(int slot)
    {
        lock (_slotLock)
        {
            // A frame of surfaces that are gone means nothing to the new ones.
            if (_users[slot] == 0 || --_users[slot] > 0)
            {
                return;
            }

            if (_watchers > 0)
            {
                SendRelease(slot);
            }
            else
            {
                _held[slot] = true;
            }
        }
    }

    public void RetainSurfaces(GameSurfaces surfaces)
    {
        foreach (var handle in surfaces.Handles)
        {
            _surfaces.Retain(handle);
        }
    }

    public void ReleaseSurfaces(GameSurfaces surfaces)
    {
        foreach (var handle in surfaces.Handles)
        {
            _surfaces.Release(handle);
        }
    }

    // Positions are 0 to 1 from the top left of the picture.
    public void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y)
    {
        Send(new GameMessage(GameMessageKind.Pointer, (uint)phase, (uint)button, 0, (float)x, (float)y));
    }

    public void SendScroll(double x, double y)
    {
        Send(new GameMessage(GameMessageKind.Scroll, 0, 0, 0, (float)x, (float)y));
    }

    // Keys are USB HID keyboard usages, which describe the physical key and belong to no engine.
    public void SendKey(ushort usage, bool isPressed)
    {
        Send(new GameMessage(GameMessageKind.Key, usage, isPressed ? 1u : 0u, 0, 0, 0));
    }

    public void ResetInput()
    {
        Send(new GameMessage(GameMessageKind.ResetInput, 0, 0, 0, 0, 0));
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _disposeSource.Cancel();
        CloseClient();

        if (_thread.IsAlive)
        {
            _thread.Join();
        }

        _listener.Dispose();
        _disposeSource.Dispose();
        _surfaces.Dispose();
        File.Delete(_socketPath);
    }

    private void Run()
    {
        while (_disposed == 0)
        {
            try
            {
                // Closing a socket does not reliably end a blocking Accept on macOS. Cancelling this one does.
                var client = _listener.AcceptAsync(_disposeSource.Token).AsTask().GetAwaiter().GetResult();
                client.SendTimeout = SendTimeout;

                // Surfaces of a game that is gone would be taken for those of the new one.
                while (_surfaces.TryReceive(TimeSpan.Zero, out var stale))
                {
                    ReleaseSurfaces(new GameSurfaces(1, 1, stale));
                }

                lock (_sendLock)
                {
                    if (_disposed == 1)
                    {
                        client.Dispose();
                        return;
                    }

                    _client = client;
                }

                Send(new GameMessage(GameMessageKind.Welcome, 0, 0, 0, 0, 0));
                Read(client);
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException or OperationCanceledException)
            {
                // The game is gone, or this link is closing.
            }

            CloseClient();

            ForgetFrames();

            if (_disposed == 0)
            {
                Disconnected?.Invoke();
            }
        }
    }

    private void Read(Socket client)
    {
        Span<byte> buffer = stackalloc byte[GameMessage.Size];

        while (true)
        {
            for (var read = 0; read < buffer.Length;)
            {
                var count = client.Receive(buffer[read..]);

                if (count == 0)
                {
                    return;
                }

                read += count;
            }

            var message = MemoryMarshal.Read<GameMessage>(buffer);

            if (message.Kind == GameMessageKind.Frame && message.A < SlotCount)
            {
                var slot = (int)message.A;
                Retain(slot);
                FrameReady?.Invoke(slot);
                Release(slot);
            }
            else if (message.Kind == GameMessageKind.Surfaces && message.A is > 0 and <= MaxSize && message.B is > 0 and <= MaxSize)
            {
                ReceiveSurfaces((int)message.A, (int)message.B);
            }
        }
    }

    private void ReceiveSurfaces(int width, int height)
    {
        if (!_surfaces.TryReceive(s_surfaceTimeout, out var handles))
        {
            return;
        }

        var surfaces = new GameSurfaces(width, height, handles);
        ForgetFrames();
        SurfacesReceived?.Invoke(surfaces);
        ReleaseSurfaces(surfaces);
    }

    private void ForgetFrames()
    {
        lock (_slotLock)
        {
            Array.Clear(_users);
            Array.Clear(_held);
        }
    }

    private void SendRelease(int slot)
    {
        Send(new GameMessage(GameMessageKind.Release, (uint)slot, 0, 0, 0, 0));
    }

    private void Send(in GameMessage message)
    {
        lock (_sendLock)
        {
            try
            {
                _client?.Send(MemoryMarshal.AsBytes(new ReadOnlySpan<GameMessage>(in message)));
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
            {
                _client?.Dispose();
                _client = null;
            }
        }
    }

    private void CloseClient()
    {
        lock (_sendLock)
        {
            _client?.Dispose();
            _client = null;
        }
    }
}
