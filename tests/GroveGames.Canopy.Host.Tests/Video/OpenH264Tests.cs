using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

[Collection("OpenH264")]
public sealed class OpenH264Tests : IAsyncLifetime
{
    private static readonly byte[][] s_colors = [[96, 160, 232], [33, 36, 20], [90, 100, 60], [0, 0, 255]];

    private readonly SemaphoreSlim _encoded;

    public OpenH264Tests()
    {
        _encoded = new SemaphoreSlim(0);
    }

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
        _encoded.Dispose();
        return ValueTask.CompletedTask;
    }

    private static byte[] CreatePicture(int width = 256, int height = 64)
    {
        var frame = new byte[Nv12Picture.GetLength(height, width)];
        Nv12Picture.WriteHeader(frame, width, height, width);

        for (var y = 0; y < height * 3 / 2; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var color = s_colors[x * s_colors.Length / width];
                var value = y < height ? 16 + 0.0979 * color[0] + 0.5041 * color[1] + 0.2568 * color[2]
                    : x % 2 == 0 ? 128 + 0.4392 * color[0] - 0.2910 * color[1] - 0.1482 * color[2]
                    : 128 - 0.0714 * color[0] - 0.3678 * color[1] + 0.4392 * color[2];
                frame[Nv12Picture.HeaderSize + y * width + x] = (byte)Math.Round(value);
            }
        }

        return frame;
    }

    private VideoEncoder CreateEncoder()
    {
        return new VideoEncoder(4_000_000, () => _encoded.Release());
    }

    private ReadOnlyMemory<byte> Encode(VideoEncoder encoder, byte[] input, long time)
    {
        byte[] buffer = [];
        Assert.True(encoder.TrySubmit(input, time));
        Assert.True(_encoded.Wait(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken));
        return encoder.TryTake(ref buffer, out var length) ? buffer.AsMemory(0, length) : default;
    }

    private static void AssertColors(FrameBuffer pictures)
    {
        byte[] picture = [];
        Assert.True(pictures.TryTake(ref picture, out var length));
        Assert.True(RawPicture.TryRead(picture.AsSpan(0, length), out var width, out var height));
        Assert.Equal((256, 64), (width, height));

        for (var i = 0; i < s_colors.Length; i++)
        {
            var pixel = picture.AsSpan(RawPicture.HeaderSize + (32 * width + i * 64 + 32) * RawPicture.PixelSize, 3);

            for (var channel = 0; channel < 3; channel++)
            {
                Assert.InRange(pixel[channel], s_colors[i][channel] - 5, s_colors[i][channel] + 5);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void Decode_WhatWasEncoded_HasTheSameColors(int frames)
    {
        var pictures = new FrameBuffer();
        using var encoder = CreateEncoder();
        using var decoder = new OpenH264Decoder(pictures, static () => { });

        for (var i = 0; i < frames; i++)
        {
            Assert.True(decoder.TryDecode(Encode(encoder, CreatePicture(), i * 16).Span));
        }

        AssertColors(pictures);
    }

    [Fact]
    public void Decode_WithTheHardwareOfApple_HasTheSameColors()
    {
        Assert.SkipUnless(AppleMedia.IsSupported, "Only macOS and iOS have it.");
        var input = CreatePicture();
        var pictures = new FrameBuffer();
        using var encoder = CreateEncoder();
        using var hardware = new AppleVideoDecoder(pictures, static () => { });
        Assert.True(hardware.TryDecode(Encode(encoder, input, 0).Span));
        Assert.True(hardware.TryDecode(Encode(encoder, input, 16).Span));
        AssertColors(pictures);

        byte[] converted = [];
        encoder.RequestKeyFrame();
        var length = EncodedPicture.Convert(Encode(encoder, input, 32).Span, default, ref converted);
        using var other = new AppleVideoDecoder(pictures, static () => { });
        Assert.True(other.TryDecode(converted.AsSpan(0, length)));
        AssertColors(pictures);

        using var hardwareEncoder = new AppleVideoEncoder(4_000_000, static () => { });
        using var decoder = new OpenH264Decoder(pictures, static () => { });
        byte[] frame = [];
        Assert.True(hardwareEncoder.TrySubmit(input, 0));
        hardwareEncoder.Finish();
        Assert.True(hardwareEncoder.TryTake(ref frame, out length));
        length = EncodedPicture.Convert(frame.AsSpan(0, length), default, ref converted);
        Assert.True(decoder.TryDecode(converted.AsSpan(0, length)));
        AssertColors(pictures);
    }

    [Fact]
    public void Encode_OnlyTheFirstFrameAndRequestedOnes_NeedNoOthers()
    {
        var input = CreatePicture();
        using var encoder = CreateEncoder();
        var starts = new List<bool>();

        for (var i = 0; i < 4; i++)
        {
            if (i == 3)
            {
                encoder.RequestKeyFrame();
            }

            starts.Add(VideoStream.IsStart(Encode(encoder, input, i * 16).Span));
        }

        Assert.Equal([true, false, false, true], starts);
    }

    [Fact]
    public void Decode_WithoutTheStart_FailsAndGoesOnWithTheNextStart()
    {
        var input = CreatePicture();
        using var encoder = CreateEncoder();
        using var decoder = new OpenH264Decoder(new FrameBuffer(), static () => { });
        Encode(encoder, input, 0);

        Assert.False(decoder.TryDecode(Encode(encoder, input, 16).Span));
        Assert.False(decoder.TryDecode([1, 2, 3]));

        encoder.RequestKeyFrame();
        Assert.True(decoder.TryDecode(Encode(encoder, input, 32).Span));
    }

    [Fact]
    public void Submit_NotAPicture_TakesTheNextOne()
    {
        using var encoder = CreateEncoder();

        Assert.False(encoder.TrySubmit([1, 2, 3, 4], 0));
        Assert.False(encoder.TrySubmit(CreatePicture(8, 8), 0));
        Assert.False(Encode(encoder, CreatePicture(), 16).IsEmpty);
    }

    [Fact]
    public void Submit_TwoFramesWait_TakesNoMoreUntilOneIsTaken()
    {
        var input = CreatePicture();
        using var encoder = CreateEncoder();
        byte[] frame = [];
        Assert.True(encoder.TrySubmit(input, 0));
        Assert.True(encoder.TrySubmit(input, 16));
        Assert.False(encoder.CanSubmit);
        Assert.False(encoder.TrySubmit(input, 32));

        Assert.True(_encoded.Wait(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken));
        Assert.True(_encoded.Wait(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken));
        Assert.True(encoder.TryTake(ref frame, out _));
        Assert.True(VideoStream.IsStart(frame));
        Assert.True(encoder.TrySubmit(input, 48));
    }

    [Fact]
    public void Dispose_WhileFramesAreRead_DoesNotEncodeThem()
    {
        var input = CreatePicture();

        for (var i = 0; i < 50; i++)
        {
            var encoder = CreateEncoder();
            encoder.TrySubmit(input, 0);
            encoder.TrySubmit(input, 16);
            encoder.Dispose();
        }
    }
}
