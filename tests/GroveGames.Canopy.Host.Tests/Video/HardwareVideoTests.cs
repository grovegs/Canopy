using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

[Collection("OpenH264")]
public sealed class HardwareVideoTests : IAsyncLifetime
{
    private const int Width = 1178;
    private const int Height = 2556;

    public async ValueTask InitializeAsync()
    {
        if (OpenH264Release.FindForThisComputer() is not { } release)
        {
            Assert.Skip("Cisco has no library for this computer.");
            return;
        }

        var directory = Path.Combine(Path.GetTempPath(), "canopy-test-openh264");
        using var http = new HttpClient();
        string path;

        try
        {
            path = await OpenH264Program.GetAsync(directory, release, http, TimeProvider.System, TestContext.Current.CancellationToken);
        }
        catch (HttpRequestException exception)
        {
            Assert.Skip($"The library did not arrive: {exception.Message}");
            return;
        }

        Assert.True(OpenH264.TryLoad(path));
    }

    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }

    // Machines that run the tests have no graphics card. The encoder on the processor goes the same way.
    private static IVideoSession Open(int width, int height)
    {
        IVideoSession? session = OperatingSystem.IsWindows() ? new WindowsVideoSession(width, height, 8_000_000, WindowsMedia.HasEncoder)
            : OperatingSystem.IsLinux() ? new LinuxVideoSession(width, height, 8_000_000, [.. LinuxMedia.Encoders, "x264enc"]) : null;
        Assert.SkipUnless(session is { IsOpen: true }, "There is no encoder of the system.");
        return session!;
    }

    private static byte[] CreatePicture(int width, int height, byte light)
    {
        var picture = new byte[width * height * 3 / 2];
        picture.AsSpan(0, width * height).Fill(light);

        for (var i = width * height; i < picture.Length; i += 2)
        {
            picture[i] = 88;
            picture[i + 1] = 165;
        }

        return picture;
    }

    [Fact]
    public void Encode_ManyPictures_EachComesAtOnceAndOnlyRequestedOnesBegin()
    {
        using var session = Open(Width, Height);
        byte[] buffer = [];
        var starts = new List<int>();

        for (var i = 0; i < 40; i++)
        {
            session.SetBitRate(i < 20 ? 8_000_000 : 4_000_000);
            var length = session.Encode(CreatePicture(Width, Height, (byte)(60 + i)), i * 16, i == 30, ref buffer);
            Assert.True(length > 0, $"Picture {i} did not come.");

            if (VideoStream.IsStart(buffer.AsSpan(0, length)))
            {
                starts.Add(i);
            }
        }

        Assert.Equal([0, 30], starts);
    }

    [Theory]
    [InlineData(256, 128)]
    [InlineData(638, 362)]
    [InlineData(Width, Height)]
    public void Encode_Picture_HasTheSameColorsAndSizeAfterwards(int width, int height)
    {
        using var session = Open(width, height);
        var pictures = new FrameBuffer();
        using var decoder = new OpenH264Decoder(pictures, static () => { });
        byte[] buffer = [];
        byte[] picture = [];

        for (var i = 0; i < 5; i++)
        {
            var length = session.Encode(CreatePicture(width, height, 166), i * 16, false, ref buffer);
            Assert.True(decoder.TryDecode(buffer.AsSpan(0, length)));
        }

        Assert.True(pictures.TryTake(ref picture, out var size));
        Assert.True(RawPicture.TryRead(picture.AsSpan(0, size), out var actualWidth, out var actualHeight));
        Assert.Equal((width, height), (actualWidth, actualHeight));
        var pixel = picture.AsSpan(RawPicture.HeaderSize + (height / 2 * width + width / 2) * RawPicture.PixelSize, 3);
        Assert.InRange(pixel[0], 90, 102);
        Assert.InRange(pixel[1], 154, 166);
        Assert.InRange(pixel[2], 226, 238);
    }
}
