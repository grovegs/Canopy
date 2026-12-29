using System.Buffers.Text;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Engines.Html;

// The browser can only send large data over HTTP. Only this computer reaches the address, and only the capture page knows its secret.
internal sealed class HtmlPictures : IDisposable
{
    private const int MaxConnections = 4;
    private const int MaxHead = 8 * 1024;
    private const int SecretSize = 32;
    private static readonly byte[] s_answer = "HTTP/1.1 204 No Content\r\n\r\n"u8.ToArray();

    private readonly Socket _listener;
    private readonly byte[] _secret;
    private readonly string _address;
    private readonly FrameBuffer _frames;
    private readonly bool _hasGraphicsCard;
    private readonly Action<GameSize> _received;
    private readonly Lock _lock;
    private readonly List<Socket> _connections;
    private bool _disposed;

    public string Address => _address;

    public HtmlPictures(FrameBuffer frames, bool hasGraphicsCard, Action<GameSize> received)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(received);

        _frames = frames;
        _hasGraphicsCard = hasGraphicsCard;
        _received = received;
        _lock = new Lock();
        _connections = [];
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(SecretSize));
        _secret = Encoding.ASCII.GetBytes(secret);
        _listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        _listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        _listener.Listen(MaxConnections);
        _address = $"http://{_listener.LocalEndPoint}/{secret}";
    }

    public void Start()
    {
        new Thread(Accept) { IsBackground = true, Name = "Browser connections" }.Start();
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
            if (_disposed || _connections.Count == MaxConnections)
            {
                return false;
            }

            _connections.Add(connection);
            return true;
        }
    }

    private void Read(Socket connection)
    {
        var head = new byte[MaxHead];
        byte[] body = [];
        byte[] picture = [];

        try
        {
            connection.NoDelay = true;

            while (TryReceive(connection, head, ref body, ref picture, out var length, out var size))
            {
                connection.Send(s_answer);
                _frames.Trade(ref picture, length);
                _received(size);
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

    private bool TryReceive(Socket connection, Span<byte> head, ref byte[] body, ref byte[] picture, out int pictureLength, out GameSize pictureSize)
    {
        pictureLength = 0;
        pictureSize = default;
        var length = 0;
        int end;

        while ((end = head[..length].IndexOf("\r\n\r\n"u8)) < 0)
        {
            var count = length < head.Length ? connection.Receive(head[length..]) : 0;

            if (count == 0)
            {
                return false;
            }

            length += count;
        }

        if (!TryReadHead(head[..end], out var width, out var height, out var isPlanar, out var isBt709))
        {
            return false;
        }

        var size = HtmlPicture.GetLength(width, height);
        var start = head[(end + 4)..length];

        if (start.Length > size)
        {
            return false;
        }

        if (body.Length < size)
        {
            body = new byte[size];
        }

        start.CopyTo(body);

        if (!connection.TryReceiveAll(body.AsSpan(start.Length, size - start.Length)))
        {
            return false;
        }

        pictureSize = new GameSize(width, height);
        pictureLength = HtmlPicture.Convert(body.AsSpan(0, size), width, height, isPlanar, isBt709, ref picture);
        return true;
    }

    private bool TryReadHead(ReadOnlySpan<byte> head, out int width, out int height, out bool isPlanar, out bool isBt709)
    {
        width = 0;
        height = 0;
        isPlanar = false;
        isBt709 = false;
        var start = "POST /"u8;

        if (!head.StartsWith(start) || head.Length < start.Length + _secret.Length || !CryptographicOperations.FixedTimeEquals(head.Slice(start.Length, _secret.Length), _secret))
        {
            return false;
        }

        var rest = head[(start.Length + _secret.Length)..];

        if (!TryReadNumber(ref rest, out width) || !TryReadNumber(ref rest, out height))
        {
            return false;
        }

        isPlanar = rest.StartsWith("/I420/"u8);

        if (!isPlanar && !rest.StartsWith("/NV12/"u8))
        {
            return false;
        }

        var matrix = rest["/I420/"u8.Length..];
        // Without a graphics card the browser says BT.709 as well, but the colors are BT.601 (Edge 159, Chrome on Windows and Linux).
        isBt709 = _hasGraphicsCard && !matrix.StartsWith("smpte170m"u8) && !matrix.StartsWith("bt470bg"u8);
        return true;
    }

    private static bool TryReadNumber(ref ReadOnlySpan<byte> text, out int number)
    {
        number = 0;

        if (!text.StartsWith("/"u8) || !Utf8Parser.TryParse(text[1..], out number, out var length) || number is <= 0 or > HtmlPicture.MaxSide)
        {
            return false;
        }

        text = text[(length + 1)..];
        return true;
    }
}
