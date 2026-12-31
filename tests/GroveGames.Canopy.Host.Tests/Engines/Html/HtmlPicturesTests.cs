using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using GroveGames.Canopy.Host.Engines.Html;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Engines.Html;

public sealed class HtmlPicturesTests : IDisposable
{
    private readonly FrameBuffer _frames;
    private readonly HtmlPictures _pictures;
    private readonly string _secret;
    private readonly int _port;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public HtmlPicturesTests()
    {
        _frames = new FrameBuffer();
        _pictures = new HtmlPictures(_frames, static _ => { });
        var parts = _pictures.Address.Split('/');
        _port = int.Parse(parts[0]);
        _secret = parts[1];
        _pictures.Start();
    }

    public void Dispose()
    {
        _pictures.Dispose();
    }

    private Socket Connect(string secret)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ReceiveTimeout = 60000 };
        socket.Connect(new IPEndPoint(IPAddress.Loopback, _port));
        socket.Send(Encoding.ASCII.GetBytes(secret));
        return socket;
    }

    private static void Send(Socket socket, int width, int height, ReadOnlySpan<byte> pixels)
    {
        var header = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(header, width);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), height);
        socket.Send(header);
        socket.Send(pixels);
    }

    private static string Read(Socket socket, int length)
    {
        var buffer = new byte[length];
        var count = 0;

        while (count < length && socket.Receive(buffer, count, length - count, SocketFlags.None) is > 0 and var read)
        {
            count += read;
        }

        return Encoding.ASCII.GetString(buffer, 0, count);
    }

    private static bool IsClosed(Socket socket)
    {
        try
        {
            return socket.Receive(new byte[1]) == 0;
        }
        catch (SocketException exception)
        {
            return exception.SocketErrorCode != SocketError.TimedOut;
        }
    }

    [Theory]
    [InlineData(35, 5)]
    [InlineData(64, 32)]
    public async Task Picture_OfTheBrowser_ArrivesAndAsksForTheNext(int width, int height)
    {
        using var socket = Connect(_secret);
        await _pictures.Connected.WaitAsync(TimeSpan.FromSeconds(60), Token);
        var pixels = new byte[width * height * 4];
        Array.Fill(pixels, (byte)255);

        for (var i = 0; i < 3; i++)
        {
            Send(socket, width, height, pixels);
            Assert.Equal("next\n", Read(socket, 5));
        }

        byte[] frame = [];
        Assert.True(SpinWait.SpinUntil(() => _frames.HasFrame, TimeSpan.FromSeconds(60)));
        Assert.True(_frames.TryTake(ref frame, out var length));
        Assert.True(Nv12Picture.TryRead(frame.AsSpan(0, length), out var newWidth, out var newHeight, out _));
        Assert.Equal((width, height), (newWidth, newHeight));
        Assert.Equal(235, frame[Nv12Picture.HeaderSize]);
    }

    [Fact]
    public async Task Commands_ToTheBrowser_AreLines()
    {
        using var socket = Connect(_secret);
        await _pictures.Connected.WaitAsync(TimeSpan.FromSeconds(60), Token);

        _pictures.SetView(450, 300, 1.5);
        _pictures.SetPaused(true);
        _pictures.SetPaused(false);

        const string Expected = "view 450 300 1.5\npause\nresume\n";
        Assert.Equal(Expected, Read(socket, Expected.Length));
    }

    [Fact]
    public async Task Connection_WithoutTheSecretOrASecondOne_IsClosed()
    {
        using var stranger = Connect(new string('0', _secret.Length));
        Assert.True(IsClosed(stranger));
        Assert.False(_pictures.Connected.IsCompleted);

        using var browser = Connect(_secret);
        await _pictures.Connected.WaitAsync(TimeSpan.FromSeconds(60), Token);
        using var second = Connect(_secret);
        Assert.True(IsClosed(second));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, -1)]
    [InlineData(100000, 100000)]
    public void Picture_OfAnImpossibleSize_ClosesTheConnection(int width, int height)
    {
        using var socket = Connect(_secret);

        Send(socket, width, height, []);

        Assert.True(IsClosed(socket));
    }
}
