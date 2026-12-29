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
    private readonly Uri _address;

    public HtmlPicturesTests()
    {
        _frames = new FrameBuffer();
        _pictures = new HtmlPictures(_frames, hasGraphicsCard: true, static _ => { });
        _address = new Uri(_pictures.Address);
        _pictures.Start();
    }

    public void Dispose()
    {
        _pictures.Dispose();
    }

    private Socket Connect()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ReceiveTimeout = 5000 };
        socket.Connect(new IPEndPoint(IPAddress.Loopback, _address.Port));
        return socket;
    }

    private static string Send(Socket socket, string path, byte[] body)
    {
        var buffer = new byte[256];

        try
        {
            socket.Send(Encoding.ASCII.GetBytes($"POST {path} HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n"));
            socket.Send(body);
            return Encoding.ASCII.GetString(buffer, 0, socket.Receive(buffer));
        }
        catch (SocketException)
        {
            return string.Empty;
        }
    }

    [Theory]
    [InlineData("I420", 35, 5)]
    [InlineData("NV12", 35, 5)]
    [InlineData("I420", 64, 32)]
    [InlineData("NV12", 64, 32)]
    public void Picture_OfEveryFormat_KeepsItsPlaces(string format, int width, int height)
    {
        using var socket = Connect();
        var columns = (width + 1) / 2;
        var rows = (height + 1) / 2;
        var body = new byte[HtmlPicture.GetLength(width, height)];

        for (var i = 0; i < width * height; i++)
        {
            body[i] = (byte)(i % 200);
        }

        for (var i = 0; i < columns * rows; i++)
        {
            var start = width * height;
            body[format == "I420" ? start + i : start + i * 2] = (byte)(i % 100);
            body[format == "I420" ? start + columns * rows + i : start + i * 2 + 1] = (byte)(100 + i % 100);
        }

        for (var time = 0; time < 3; time++)
        {
            Assert.StartsWith("HTTP/1.1 204", Send(socket, $"{_address.AbsolutePath}/{width}/{height}/{format}/smpte170m", body));
        }

        byte[] frame = [];
        Assert.True(SpinWait.SpinUntil(() => _frames.HasFrame, TimeSpan.FromSeconds(5)));
        Assert.True(_frames.TryTake(ref frame, out var length));
        Assert.True(Nv12Picture.TryRead(frame.AsSpan(0, length), out var newWidth, out var newHeight, out var stride));
        Assert.Equal((width, height), (newWidth, newHeight));
        var picture = frame.AsSpan(Nv12Picture.HeaderSize);

        for (var i = 0; i < width * height; i++)
        {
            Assert.Equal(i % 200, picture[i / width * stride + i % width]);
        }

        for (var i = 0; i < columns * rows; i++)
        {
            Assert.Equal((i % 100, 100 + i % 100), (picture[(height + i / columns) * stride + i % columns * 2], picture[(height + i / columns) * stride + i % columns * 2 + 1]));
        }
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/0000000000000000000000000000000000000000000000000000000000000000/2/2/I420/bt709")]
    [InlineData("{secret}/0/2/I420/bt709")]
    [InlineData("{secret}/99999/99999/I420/bt709")]
    [InlineData("{secret}/2/2/RGBA/rgb")]
    public void Request_WithoutTheSecretOrASize_IsTurnedAway(string path)
    {
        using var socket = Connect();

        Assert.Equal(string.Empty, Send(socket, path.Replace("{secret}", _address.AbsolutePath), new byte[6]));

        Assert.False(_frames.HasFrame);
    }
}
