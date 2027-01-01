using GroveGames.Canopy.App.Examples;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.App.Tests.Examples;

public sealed class ExampleGameTests
{
    [Fact]
    public void TryTakeFrame_AfterATick_IsAPictureOnce()
    {
        using var game = new ExampleGame(TimeProvider.System);
        byte[] buffer = [];
        Assert.False(game.TryTakeFrame(ref buffer, out _));

        game.Tick();

        Assert.True(game.TryTakeFrame(ref buffer, out var length));
        Assert.True(RawPicture.TryRead(buffer.AsSpan(0, length), out var width, out var height));
        Assert.Equal((360, 640), (width, height));
        Assert.True(buffer.AsSpan(RawPicture.HeaderSize, length - RawPicture.HeaderSize).ContainsAnyExcept((byte)0));
        Assert.False(game.TryTakeFrame(ref buffer, out _));
    }

    [Fact]
    public void Resize_AnotherShape_IsTheShapeOfThePicture()
    {
        using var game = new ExampleGame(TimeProvider.System);
        byte[] buffer = [];

        game.Resize(new GameSize(1920, 1080));
        game.Tick();

        Assert.True(game.TryTakeFrame(ref buffer, out var length));
        Assert.True(RawPicture.TryRead(buffer.AsSpan(0, length), out var width, out var height));
        Assert.Equal((360, 202), (width, height));
    }

    [Fact]
    public void SendPointer_OnALeaf_CountsIt()
    {
        using var game = new ExampleGame(TimeProvider.System);

        for (var y = 0.0; y <= 1; y += 0.05)
        {
            for (var x = 0.0; x <= 1; x += 0.1)
            {
                game.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Left, x, y);
            }
        }

        Assert.True(game.Score > 0);
    }

    [Fact]
    public void Tick_ManyFrames_AllocatesNothing()
    {
        using var game = new ExampleGame(TimeProvider.System);
        game.Apply(ExampleChange.More);

        for (var i = 0; i < 100; i++)
        {
            game.Tick();
        }

        var allocated = long.MaxValue;

        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < 200; i++)
            {
                game.Tick();
            }

            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, allocated);
    }
}
