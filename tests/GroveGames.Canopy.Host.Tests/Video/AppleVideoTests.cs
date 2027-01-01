using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

public sealed class AppleVideoTests
{
    private static readonly byte[][] s_colors = [[96, 160, 232], [33, 36, 20], [90, 100, 60], [0, 0, 255]];

    public AppleVideoTests()
    {
        Assert.SkipUnless(AppleMedia.IsSupported, "Only macOS and iOS have it.");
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

    private static bool TryEncode(AppleVideoEncoder encoder, ReadOnlySpan<byte> input, long time, out ReadOnlyMemory<byte> frame)
    {
        byte[] buffer = [];
        frame = default;

        if (!encoder.TrySubmit(input, time))
        {
            return false;
        }

        encoder.Finish();
        var isEncoded = encoder.TryTake(ref buffer, out var length);
        frame = buffer.AsMemory(0, length);
        return isEncoded;
    }

    private static void AssertColors(byte[] picture, int width)
    {
        for (var i = 0; i < s_colors.Length; i++)
        {
            var pixel = picture.AsSpan(RawPicture.HeaderSize + (32 * width + i * 64 + 32) * RawPicture.PixelSize, 3);

            for (var channel = 0; channel < 3; channel++)
            {
                Assert.InRange(pixel[channel], s_colors[i][channel] - 4, s_colors[i][channel] + 4);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void Decode_WhatWasEncoded_HasTheSameColors(int frames)
    {
        using var encoder = new AppleVideoEncoder(4_000_000, static () => { });
        var pictures = new FrameBuffer();
        using var decoder = new AppleVideoDecoder(pictures, static () => { });
        byte[] picture = [];

        for (var i = 0; i < frames; i++)
        {
            Assert.True(TryEncode(encoder, CreatePicture(), i * 16, out var frame));
            Assert.True(decoder.TryDecode(frame.Span));
        }

        Assert.True(pictures.TryTake(ref picture, out var length));
        Assert.True(RawPicture.TryRead(picture.AsSpan(0, length), out var width, out var height));
        Assert.Equal((256, 64), (width, height));

        AssertColors(picture, width);
    }

    [Fact]
    public void Encode_OnlyTheFirstFrameAndRequestedOnes_NeedNoOthers()
    {
        var input = CreatePicture();
        using var encoder = new AppleVideoEncoder(4_000_000, static () => { });
        var starts = new List<bool>();

        for (var i = 0; i < 4; i++)
        {
            if (i == 3)
            {
                encoder.RequestKeyFrame();
            }

            Assert.True(TryEncode(encoder, input, i * 16, out var frame));
            starts.Add(VideoStream.IsStart(frame.Span));
        }

        Assert.Equal([true, false, false, true], starts);
    }

    [Fact]
    public void Decode_WithoutTheStart_FailsAndGoesOnWithTheNextStart()
    {
        var input = CreatePicture();
        using var encoder = new AppleVideoEncoder(4_000_000, static () => { });
        var pictures = new FrameBuffer();
        using var decoder = new AppleVideoDecoder(pictures, static () => { });
        TryEncode(encoder, input, 0, out _);
        TryEncode(encoder, input, 16, out var second);
        Assert.False(decoder.TryDecode(second.Span));
        Assert.False(decoder.TryDecode([1, 2, 3]));

        encoder.RequestKeyFrame();
        TryEncode(encoder, input, 32, out var start);

        Assert.True(decoder.TryDecode(start.Span));
    }

    [Fact]
    public void Encode_NotAPicture_Fails()
    {
        using var encoder = new AppleVideoEncoder(4_000_000, static () => { });

        Assert.False(TryEncode(encoder, [1, 2, 3, 4], 0, out _));
    }

    [Fact]
    public void EncodeAndDecode_ManyFrames_AllocateNothing()
    {
        var input = CreatePicture();
        using var encoder = new AppleVideoEncoder(4_000_000, static () => { });
        var pictures = new FrameBuffer();
        using var decoder = new AppleVideoDecoder(pictures, static () => { });
        byte[] frame = [];
        Run(0);

        var allocated = long.MaxValue;

        for (var round = 1; round <= 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            Run(round);
            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, allocated);

        void Run(int round)
        {
            for (var i = 0; i < 60; i++)
            {
                encoder.TrySubmit(input, (round * 60 + i) * 16);
                encoder.Finish();
                encoder.TryTake(ref frame, out var length);
                decoder.TryDecode(frame.AsSpan(0, length));
            }
        }
    }

    [Fact]
    public void Submit_TwoFramesWait_TakesNoMoreUntilOneIsTaken()
    {
        var input = CreatePicture();
        using var encoder = new AppleVideoEncoder(4_000_000, static () => { });
        byte[] frame = [];
        Assert.True(encoder.TrySubmit(input, 0));
        Assert.True(encoder.TrySubmit(input, 16));
        encoder.Finish();

        Assert.False(encoder.CanSubmit);
        Assert.False(encoder.TrySubmit(input, 32));

        Assert.True(encoder.TryTake(ref frame, out _));
        Assert.True(VideoStream.IsStart(frame));
        Assert.True(encoder.TrySubmit(input, 48));
    }
}
