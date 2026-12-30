using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Engines.Html;

internal sealed class HtmlPictures : IDisposable
{
    private const int MaxSide = 8192;
    private const int MaxConnections = 4;
    private const int HeaderSize = 8;
    private const int SecretSize = 32;
    private const int BufferSize = 4 * 1024 * 1024;
    private static readonly byte[] s_next = "next\n"u8.ToArray();

    private readonly Socket _listener;
    private readonly byte[] _secret;
    private readonly string _address;
    private readonly FrameBuffer _frames;
    private readonly Action<GameSize> _received;
    private readonly Lock _lock;
    private readonly List<Socket> _connections;
    private readonly TaskCompletionSource _connected;
    private Socket? _browser;
    private bool _disposed;

    public string Address => _address;
    public Task Connected => _connected.Task;

    public HtmlPictures(FrameBuffer frames, Action<GameSize> received)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(received);

        _frames = frames;
        _received = received;
        _lock = new Lock();
        _connections = [];
        _connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(SecretSize));
        _secret = Encoding.ASCII.GetBytes(secret);
        _listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        _listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        _listener.Listen(MaxConnections);
        _address = string.Create(CultureInfo.InvariantCulture, $"{((IPEndPoint)_listener.LocalEndPoint!).Port}/{secret}");
    }

    public void Start()
    {
        new Thread(Accept) { IsBackground = true, Name = "Browser connections" }.Start();
    }

    public void SetView(int width, int height, double scale)
    {
        Send(string.Create(CultureInfo.InvariantCulture, $"view {width} {height} {scale}\n"));
    }

    public void Reload()
    {
        Send("reload\n");
    }

    public void SetPaused(bool isPaused)
    {
        Send(isPaused ? "pause\n" : "resume\n");
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;

            foreach (var connection in _connections)
            {
                connection.Dispose();
            }
        }

        _listener.Dispose();
    }

    private void Accept()
    {
        try
        {
            while (true)
            {
                var connection = _listener.Accept();

                if (TryAdd(connection))
                {
                    new Thread(() => Read(connection)) { IsBackground = true, Name = "Browser pictures" }.Start();
                }
                else
                {
                    connection.Dispose();
                }
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
        }
    }

    private bool TryAdd(Socket connection)
    {
        lock (_lock)
        {
            if (_disposed || _browser is not null || _connections.Count == MaxConnections)
            {
                return false;
            }

            _connections.Add(connection);
            return true;
        }
    }

    private bool TryChoose(Socket connection)
    {
        lock (_lock)
        {
            if (_browser is not null)
            {
                return false;
            }

            _browser = connection;
            return true;
        }
    }

    private void Read(Socket connection)
    {
        try
        {
            connection.NoDelay = true;
            connection.ReceiveBufferSize = BufferSize;
            Span<byte> secret = stackalloc byte[SecretSize * 2];

            if (connection.TryReceiveAll(secret) && CryptographicOperations.FixedTimeEquals(secret, _secret) && TryChoose(connection))
            {
                _connected.TrySetResult();
                ReadPictures(connection);
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
        }

        connection.Dispose();

        lock (_lock)
        {
            _connections.Remove(connection);
        }
    }

    private void ReadPictures(Socket connection)
    {
        Span<byte> header = stackalloc byte[HeaderSize];
        byte[] pixels = [];
        byte[] picture = [];

        while (connection.TryReceiveAll(header))
        {
            var width = BinaryPrimitives.ReadInt32LittleEndian(header);
            var height = BinaryPrimitives.ReadInt32LittleEndian(header[4..]);

            if (width is <= 0 or > MaxSide || height is <= 0 or > MaxSide)
            {
                return;
            }

            var size = width * height * RawPicture.PixelSize;

            if (pixels.Length < size)
            {
                pixels = new byte[size];
            }

            if (!connection.TryReceiveAll(pixels.AsSpan(0, size)))
            {
                return;
            }

            lock (_lock)
            {
                connection.Send(s_next);
            }

            var length = Nv12Picture.FromBgra(pixels.AsSpan(0, size), width, height, ref picture);
            _frames.Trade(ref picture, length);
            _received(new GameSize(width, height));
        }
    }

    private void Send(string command)
    {
        lock (_lock)
        {
            try
            {
                _browser?.Send(Encoding.ASCII.GetBytes(command));
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
            {
            }
        }
    }
}
