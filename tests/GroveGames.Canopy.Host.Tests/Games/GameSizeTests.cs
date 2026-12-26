using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Tests.Games;

public sealed class GameSizeTests
{
    [Theory]
    [InlineData("1080x1920")]
    [InlineData(" 1080 × 1920 ")]
    [InlineData("1080*1920")]
    [InlineData("1080 1920")]
    [InlineData("1080X1920")]
    public void TryParse_WhatAPersonWrites_IsTheSize(string text)
    {
        Assert.True(GameSize.TryParse(text, out var size));
        Assert.Equal(new GameSize(1080, 1920), size);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1080")]
    [InlineData("x1920")]
    [InlineData("-1080x1920")]
    [InlineData("1080x-1920")]
    [InlineData("1080x19.5")]
    [InlineData("10x1920")]
    [InlineData("1080x99999999999")]
    [InlineData("1080x9000")]
    public void TryParse_NoUsableSize_IsRefused(string text)
    {
        Assert.False(GameSize.TryParse(text, out _));
    }
}
