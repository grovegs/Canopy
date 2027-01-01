using System.Runtime.CompilerServices;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Tests.Games;

public sealed class GameMessageTests
{
    [Fact]
    public void Size_WireFormat_Is24Bytes()
    {
        Assert.Equal(24, GameMessage.Size);
        Assert.Equal(24, Unsafe.SizeOf<GameMessage>());
    }
}
