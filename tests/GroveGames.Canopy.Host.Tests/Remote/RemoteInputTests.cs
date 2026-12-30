using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Host.Tests.Remote;

public sealed class RemoteInputTests
{
    private static byte[] Write(RemoteInput input)
    {
        var buffer = new byte[RemoteInput.MaxSize];
        return buffer[..input.Write(buffer)];
    }

    [Fact]
    public void TryRead_WhatWasWritten_IsTheSame()
    {
        Assert.True(RemoteInput.TryRead(Write(RemoteInput.Pointer(ulong.MaxValue, GamePointerPhase.Released, GamePointerButton.Middle, 0.25, -0.5)), out var pointer));
        Assert.True(RemoteInput.TryRead(Write(RemoteInput.Key(7, 0x2C, "ğ", true)), out var key));
        Assert.True(RemoteInput.TryRead(Write(RemoteInput.Resize(7, 800, 600, 2)), out var size));

        Assert.Equal((RemoteInputKind.Pointer, ulong.MaxValue, GamePointerPhase.Released, GamePointerButton.Middle, 0.25, -0.5), (pointer.Kind, pointer.Tab, pointer.Phase, pointer.Button, pointer.X, pointer.Y));
        Assert.Equal((RemoteInputKind.Key, 0x2C, "ğ", true), (key.Kind, key.Usage, key.Text, key.IsPressed));
        Assert.Equal((800, 600, 2), (size.X, size.Y, size.Scale));
    }

    [Fact]
    public void TryRead_WhatNoCanopySends_IsRefused()
    {
        var kind = Write(RemoteInput.Scroll(1, 0, 0));
        kind[1] = 99;
        var phase = Write(RemoteInput.Pointer(1, GamePointerPhase.Moved, GamePointerButton.Left, 0, 0));
        phase[2] = 99;

        Assert.False(RemoteInput.TryRead(kind, out _));
        Assert.False(RemoteInput.TryRead(phase, out _));
        Assert.False(RemoteInput.TryRead(phase.AsSpan(0, 12), out _));
        Assert.False(RemoteInput.TryRead(new byte[RemoteInput.MaxSize + 1], out _));
        Assert.False(RemoteInput.TryRead(Write(RemoteInput.Scroll(1, double.NaN, 0)), out _));
        Assert.False(RemoteInput.TryRead(Write(RemoteInput.Resize(1, 1_000_000, 600, 2)), out _));
        Assert.False(RemoteInput.TryRead(Write(RemoteInput.Resize(1, 800, 600, double.PositiveInfinity)), out _));
    }

    [Fact]
    public void WriteAndTryRead_ManyMoves_DoNotAllocate()
    {
        Span<byte> buffer = stackalloc byte[RemoteInput.MaxSize];
        RemoteInput.TryRead(buffer[..RemoteInput.Pointer(1, GamePointerPhase.Moved, GamePointerButton.Left, 0, 0).Write(buffer)], out _);
        var allocated = long.MaxValue;

        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < 100; i++)
            {
                RemoteInput.TryRead(buffer[..RemoteInput.Pointer(1, GamePointerPhase.Moved, GamePointerButton.Left, i, i).Write(buffer)], out _);
            }

            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, allocated);
    }
}
