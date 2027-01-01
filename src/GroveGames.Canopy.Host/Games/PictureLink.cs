using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Games;

internal sealed class PictureLink : IViewStream, IDisposable
{
    private const int MaxPicture = 64 * 1024 * 1024;
    private const int SecretSize = 32;
    private const int SendTimeout = 100;
    private const int GreetingTimeout = 2000;

    private readonly string _socketPath;
    private readonly string _portPath;
    private readonly bool _usesPort;
    private readonly FrameBuffer _frames;
    private readonly Lock _startLock;
    private readonly Lock _sendLock;
    private CancellationTokenSource? _source;
    private Thread? _thread;
    private Socket? _client;
    private byte[] _picture;
    private bool _isPaused;
    private volatile bool _isRunning;

    public bool IsRunning => _isRunning;
    public bool HasFrame => _frames.HasFrame;

    public event Action? RunningChanged;
    public event Action? FrameReady;
    public event Action<GameSize>? ViewChanged;

    public PictureLink(string socketPath, string portPath, bool usesPort)
    {
        ArgumentException.ThrowIfNullOrEmpty(socketPath);
        ArgumentException.ThrowIfNullOrEmpty(portPath);

        _socketPath = socketPath;
        _portPath = portPath;
        _usesPort = usesPort;
        _frames = new FrameBuffer();
        _startLock = new Lock();
        _sendLock = new Lock();
        _picture = [];
        _isPaused = true;
    }

    public void Start()
    {
        lock (_startLock)
        {
            if (_source is not null)
            {
                return;
            }

            var secret = _usesPort ? Convert.ToHexString(RandomNumberGenerator.GetBytes(SecretSize)) : string.Empty;
            var listener = Listen(secret);
            var source = new CancellationTokenSource();
            _source = source;
            _thread = new Thread(() => Run(listener, Encoding.ASCII.GetBytes(secret), source.Token)) { IsBackground = true, Name = "Picture link" };
            _thread.Start();
        }
    }

    public void Stop()
    {
        lock (_startLock)
        {
            if (_source is not { } source)
            {
                return;
            }

            source.Cancel();
            CloseClient();
            _thread!.Join();
            source.Dispose();
            _source = null;
            _thread = null;
            File.Delete(_usesPort ? _portPath : _socketPath);
        }
    }

    public bool TryTakeFrame(ref byte[] buffer, out int length)
    {
        return _frames.TryTake(ref buffer, out length);
    }

    public void SetView(int width, int height, double scale)
    {
        ViewChanged?.Invoke(new GameSize((int)Math.Round(width * scale), (int)Math.Round(height * scale)));
    }

    public void SetPaused(bool isPaused)
    {
        lock (_sendLock)
        {
            _isPaused = isPaused;
            SendPause();
        }
    }

    public void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y)
    {
        Send(new GameMessage(GameMessageKind.Pointer, (uint)phase, (uint)button, 0, (float)x, (float)y));
    }

    public void SendScroll(double x, double y)
    {
        Send(new GameMessage(GameMessageKind.Scroll, 0, 0, 0, (float)x, (float)y));
    }

    public void SendKey(ushort usage, string text, bool isPressed)
    {
        Send(new GameMessage(GameMessageKind.Key, usage, isPressed ? 1u : 0u, 0, 0, 0));
    }

    public void ResetInput()
    {
        Send(new GameMessage(GameMessageKind.ResetInput, 0, 0, 0, 0, 0));
    }

    public void Dispose()
    {
        Stop();
    }

    private Socket Listen(string secret)
    {
        PrivateFiles.CreateDirectory(Path.GetDirectoryName(_socketPath)!);
        File.Delete(_socketPath);
        File.Delete(_portPath);
        var listener = _usesPort ? new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) : new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

        try
        {
            listener.Bind(_usesPort ? new IPEndPoint(IPAddress.Loopback, 0) : new UnixDomainSocketEndPoint(_socketPath));
            listener.Listen(1);

            if (_usesPort)
            {
                using (var file = PrivateFiles.Open(_portPath + ".new", FileMode.Create))
                {
                    file.Write(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{((IPEndPoint)listener.LocalEndPoint!).Port} {secret}")));
                }

                File.Move(_portPath + ".new", _portPath, overwrite: true);
            }

            return listener;
        }
        catch (Exception exception) when (exception is SocketException or ArgumentException)
        {
            listener.Dispose();
            throw new IOException(exception.Message, exception);
        }
        catch (IOException)
        {
            listener.Dispose();
            throw;
        }
    }

    private void Run(Socket listener, byte[] secret, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var client = listener.AcceptAsync(cancellationToken).AsTask().GetAwaiter().GetResult();

                if (!IsGame(client, secret))
                {
                    client.Dispose();
                    continue;
                }

                client.SendTimeout = SendTimeout;
                client.ReceiveTimeout = 0;

                lock (_sendLock)
                {
                    _client = client;

                    if (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }

                    Send(new GameMessage(GameMessageKind.Welcome, 0, 0, 0, 0, 0));
                    SendPause();
                }

                Read(client);
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException or OperationCanceledException)
            {
            }

            CloseClient();
            ShowRunning(false);
        }

        CloseClient();
        listener.Dispose();
    }

    private static bool IsGame(Socket client, byte[] secret)
    {
        if (secret.Length == 0)
        {
            return true;
        }

        try
        {
            client.NoDelay = true;
            client.ReceiveTimeout = GreetingTimeout;
            var greeting = new byte[secret.Length];
            return client.TryReceiveAll(greeting) && CryptographicOperations.FixedTimeEquals(greeting, secret);
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private void Read(Socket client)
    {
        Span<byte> buffer = stackalloc byte[GameMessage.Size];

        while (client.TryReceiveAll(buffer))
        {
            var message = MemoryMarshal.Read<GameMessage>(buffer);

            if (message.Kind == GameMessageKind.Surfaces)
            {
                ShowRunning(true);
            }
            else if (message.Kind != GameMessageKind.Picture || message.A is 0 or > MaxPicture || !TryReadPicture(client, (int)message.A))
            {
                return;
            }
        }
    }

    private bool TryReadPicture(Socket client, int length)
    {
        if (_picture.Length < length)
        {
            _picture = new byte[length];
        }

        if (!client.TryReceiveAll(_picture.AsSpan(0, length)) || !Nv12Picture.TryRead(_picture.AsSpan(0, length), out _, out _, out _))
        {
            return false;
        }

        _frames.Trade(ref _picture, length);
        FrameReady?.Invoke();
        return true;
    }

    private void ShowRunning(bool isRunning)
    {
        if (_isRunning == isRunning)
        {
            return;
        }

        _frames.Clear();
        _isRunning = isRunning;
        RunningChanged?.Invoke();
    }

    private void SendPause()
    {
        Send(new GameMessage(GameMessageKind.Pause, _isPaused ? 1u : 0u, 0, 0, 0, 0));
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
