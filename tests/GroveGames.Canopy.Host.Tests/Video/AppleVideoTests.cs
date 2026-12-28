using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

public sealed class AppleVideoTests
{
    // 256 x 64 with four areas of one color each, made with SkiaSharp.
    private const string Picture = "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAIBAQEBAQIBAQECAgICAgQDAgICAgUEBAMEBgUGBgYFBgYGBwkIBgcJBwYGCAsICQoKCgoKBggLDAsKDAkKCgr/2wBDAQICAgICAgUDAwUKBwYHCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgr/wAARCABAAQADASIAAhEBAxEB/8QAGAABAAMBAAAAAAAAAAAAAAAAAAYICgn/xAAUEAEAAAAAAAAAAAAAAAAAAAAA/8QAGQEBAQADAQAAAAAAAAAAAAAAAAgDBgoJ/8QAFBEBAAAAAAAAAAAAAAAAAAAAAP/aAAwDAQACEQMRAD8AtwAk9UgAAAAADOGArRHYAAAAAC8ADI1MAAAAABEwElukgAAAAAB2IAY3lOAAAAAAzhgK0R2AAAAAAvAAyNTAAAAAARMBJbpIAAAAAAdiAGN5TgAAAAAM4YCtEdgAAAAALwAMjUwAAAAAETASW6SAAAAAAHYgBjeU4AAAAADOGArRHYAAAAAC8ADI1MAAAAABEwElukgAAAAAB//Z";
    private static readonly byte[][] s_colors = [[96, 160, 232], [33, 36, 20], [90, 100, 60], [0, 0, 255]];

    public AppleVideoTests()
    {
        Assert.SkipUnless(AppleMedia.IsSupported, "Only macOS and iOS have it.");
    }

    private static bool TryEncode(AppleVideoEncoder encoder, ReadOnlySpan<byte> jpeg, long time, out ReadOnlyMemory<byte> frame)
    {
        byte[] buffer = [];
        frame = default;

        if (!encoder.TrySubmit(jpeg, time))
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
        using var decoder = new AppleVideoDecoder();
        byte[] picture = [];
        var length = 0;

        for (var i = 0; i < frames; i++)
        {
            Assert.True(TryEncode(encoder, Convert.FromBase64String(Picture), i * 16, out var frame));
            Assert.True(decoder.TryDecode(frame.Span, ref picture, out length));
        }

        Assert.True(RawPicture.TryRead(picture.AsSpan(0, length), out var width, out var height));
        Assert.Equal((256, 64), (width, height));

        AssertColors(picture, width);
    }

    [Fact]
    public void Encode_OnlyTheFirstFrameAndRequestedOnes_NeedNoOthers()
    {
        var jpeg = Convert.FromBase64String(Picture);
        using var encoder = new AppleVideoEncoder(4_000_000, static () => { });
        var starts = new List<bool>();

        for (var i = 0; i < 4; i++)
        {
            if (i == 3)
            {
                encoder.RequestKeyFrame();
            }

            Assert.True(TryEncode(encoder, jpeg, i * 16, out var frame));
            starts.Add(AppleVideoDecoder.IsStart(frame.Span));
        }

        Assert.Equal([true, false, false, true], starts);
    }

    [Fact]
    public void Decode_WithoutTheStart_FailsAndGoesOnWithTheNextStart()
    {
        var jpeg = Convert.FromBase64String(Picture);
        using var encoder = new AppleVideoEncoder(4_000_000, static () => { });
        using var decoder = new AppleVideoDecoder();
        byte[] picture = [];
        TryEncode(encoder, jpeg, 0, out _);
        TryEncode(encoder, jpeg, 16, out var second);
        Assert.False(decoder.TryDecode(second.Span, ref picture, out _));
        Assert.False(decoder.TryDecode([1, 2, 3], ref picture, out _));

        encoder.RequestKeyFrame();
        TryEncode(encoder, jpeg, 32, out var start);

        Assert.True(decoder.TryDecode(start.Span, ref picture, out _));
    }

    [Fact]
    public void Encode_NotAJpeg_Fails()
    {
        using var encoder = new AppleVideoEncoder(4_000_000, static () => { });

        Assert.False(TryEncode(encoder, [1, 2, 3, 4], 0, out _));
    }

    [Fact]
    public void EncodeAndDecode_ManyFrames_AllocateNothing()
    {
        var jpeg = Convert.FromBase64String(Picture);
        using var encoder = new AppleVideoEncoder(4_000_000, static () => { });
        using var decoder = new AppleVideoDecoder();
        byte[] picture = [];
        byte[] frame = [];
        Run(0);

        var allocated = long.MaxValue;

        // A collection that another test causes counts the unused rest of this thread's memory, so one clean round is enough.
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
                encoder.TrySubmit(jpeg, (round * 60 + i) * 16);
                encoder.Finish();
                encoder.TryTake(ref frame, out var length);
                decoder.TryDecode(frame.AsSpan(0, length), ref picture, out _);
            }
        }
    }

    [Fact]
    public void Submit_TwoFramesWait_TakesNoMoreUntilOneIsTaken()
    {
        var jpeg = Convert.FromBase64String(Picture);
        using var encoder = new AppleVideoEncoder(4_000_000, static () => { });
        byte[] frame = [];
        Assert.True(encoder.TrySubmit(jpeg, 0));
        Assert.True(encoder.TrySubmit(jpeg, 16));
        encoder.Finish();

        Assert.False(encoder.CanSubmit);
        Assert.False(encoder.TrySubmit(jpeg, 32));

        Assert.True(encoder.TryTake(ref frame, out _));
        Assert.True(AppleVideoDecoder.IsStart(frame));
        Assert.True(encoder.TrySubmit(jpeg, 48));
    }
}
