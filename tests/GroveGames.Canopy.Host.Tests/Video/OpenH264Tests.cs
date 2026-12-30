using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

public sealed class OpenH264Tests : IAsyncLifetime
{
    private const string Picture = "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAIBAQEBAQIBAQECAgICAgQDAgICAgUEBAMEBgUGBgYFBgYGBwkIBgcJBwYGCAsICQoKCgoKBggLDAsKDAkKCgr/2wBDAQICAgICAgUDAwUKBwYHCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgr/wAARCABAAQADASIAAhEBAxEB/8QAGAABAAMBAAAAAAAAAAAAAAAAAAYICgn/xAAUEAEAAAAAAAAAAAAAAAAAAAAA/8QAGQEBAQADAQAAAAAAAAAAAAAAAAgDBgoJ/8QAFBEBAAAAAAAAAAAAAAAAAAAAAP/aAAwDAQACEQMRAD8AtwAk9UgAAAAADOGArRHYAAAAAC8ADI1MAAAAABEwElukgAAAAAB2IAY3lOAAAAAAzhgK0R2AAAAAAvAAyNTAAAAAARMBJbpIAAAAAAdiAGN5TgAAAAAM4YCtEdgAAAAALwAMjUwAAAAAETASW6SAAAAAAHYgBjeU4AAAAADOGArRHYAAAAAC8ADI1MAAAAABEwElukgAAAAAB//Z";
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

    private OpenH264Encoder CreateEncoder()
    {
        return new OpenH264Encoder(4_000_000, () => _encoded.Release());
    }

    private ReadOnlyMemory<byte> Encode(OpenH264Encoder encoder, byte[] jpeg, long time)
    {
        byte[] buffer = [];
        Assert.True(encoder.TrySubmit(jpeg, time));
        Assert.True(_encoded.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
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
            Assert.True(decoder.TryDecode(Encode(encoder, Convert.FromBase64String(Picture), i * 16).Span));
        }

        AssertColors(pictures);
    }

    [Fact]
    public void Decode_WithTheHardwareOfApple_HasTheSameColors()
    {
        Assert.SkipUnless(AppleMedia.IsSupported, "Only macOS and iOS have it.");
        var jpeg = Convert.FromBase64String(Picture);
        var pictures = new FrameBuffer();
        using var encoder = CreateEncoder();
        using var hardware = new AppleVideoDecoder(pictures, static () => { });
        Assert.True(hardware.TryDecode(Encode(encoder, jpeg, 0).Span));
        Assert.True(hardware.TryDecode(Encode(encoder, jpeg, 16).Span));
        AssertColors(pictures);

        using var hardwareEncoder = new AppleVideoEncoder(4_000_000, static () => { });
        using var decoder = new OpenH264Decoder(pictures, static () => { });
        byte[] frame = [];
        Assert.True(hardwareEncoder.TrySubmit(jpeg, 0));
        hardwareEncoder.Finish();
        Assert.True(hardwareEncoder.TryTake(ref frame, out var length));
        Assert.True(decoder.TryDecode(frame.AsSpan(0, length)));
        AssertColors(pictures);
    }

    [Fact]
    public void Encode_OnlyTheFirstFrameAndRequestedOnes_NeedNoOthers()
    {
        var jpeg = Convert.FromBase64String(Picture);
        using var encoder = CreateEncoder();
        var starts = new List<bool>();

        for (var i = 0; i < 4; i++)
        {
            if (i == 3)
            {
                encoder.RequestKeyFrame();
            }

            starts.Add(VideoStream.IsStart(Encode(encoder, jpeg, i * 16).Span));
        }

        Assert.Equal([true, false, false, true], starts);
    }

    [Fact]
    public void Decode_WithoutTheStart_FailsAndGoesOnWithTheNextStart()
    {
        var jpeg = Convert.FromBase64String(Picture);
        using var encoder = CreateEncoder();
        using var decoder = new OpenH264Decoder(new FrameBuffer(), static () => { });
        Encode(encoder, jpeg, 0);

        Assert.False(decoder.TryDecode(Encode(encoder, jpeg, 16).Span));
        Assert.False(decoder.TryDecode([1, 2, 3]));

        encoder.RequestKeyFrame();
        Assert.True(decoder.TryDecode(Encode(encoder, jpeg, 32).Span));
    }

    [Fact]
    public void Encode_NotAJpeg_GoesOnWithTheNextPicture()
    {
        using var encoder = CreateEncoder();

        Assert.True(Encode(encoder, [1, 2, 3, 4], 0).IsEmpty);
        Assert.False(Encode(encoder, Convert.FromBase64String(Picture), 16).IsEmpty);
        Assert.True(Encode(encoder, [1, 2, 3, 4], 32).IsEmpty);
        Assert.False(Encode(encoder, Convert.FromBase64String(Picture), 48).IsEmpty);
    }

    [Fact]
    public void Submit_TwoFramesWait_TakesNoMoreUntilOneIsTaken()
    {
        var jpeg = Convert.FromBase64String(Picture);
        using var encoder = CreateEncoder();
        byte[] frame = [];
        Assert.True(encoder.TrySubmit(jpeg, 0));
        Assert.True(encoder.TrySubmit(jpeg, 16));
        Assert.False(encoder.CanSubmit);
        Assert.False(encoder.TrySubmit(jpeg, 32));

        Assert.True(_encoded.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
        Assert.True(_encoded.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
        Assert.True(encoder.TryTake(ref frame, out _));
        Assert.True(VideoStream.IsStart(frame));
        Assert.True(encoder.TrySubmit(jpeg, 48));
    }

    [Fact]
    public void Dispose_WhileFramesAreRead_DoesNotEncodeThem()
    {
        var jpeg = Convert.FromBase64String(Picture);

        for (var i = 0; i < 50; i++)
        {
            var encoder = CreateEncoder();
            encoder.TrySubmit(jpeg, 0);
            encoder.TrySubmit(jpeg, 16);
            encoder.Dispose();
        }
    }
}
