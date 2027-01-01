using GroveGames.Canopy.Host.Engines.Godot;

namespace GroveGames.Canopy.Host.Tests.Engines.Godot;

public sealed class GodotKeyTests
{
    [Theory]
    [InlineData(0x04, 'A')]
    [InlineData(0x27, '0')]
    [InlineData(0x2C, ' ')]
    [InlineData(0x45, 0x400027)]
    [InlineData(0x52, 0x400010)]
    [InlineData(0x61, 0x40008F)]
    [InlineData(0x62, 0x400086)]
    [InlineData(0xE7, 0x400017)]
    [InlineData(0x00, 0)]
    public void GetPlace_Usage_IsTheNumberInGodot(ushort usage, int expected)
    {
        Assert.Equal(expected, GodotKey.GetPlace(usage));
    }

    [Fact]
    public void GetKey_OtherLayout_IsWhatTheKeyTypes()
    {
        Assert.Equal('A', GodotKey.GetKey('Q', "a"));
        Assert.Equal('Q', GodotKey.GetKey('Q', string.Empty));
        Assert.Equal('A', GodotKey.GetKey('A', "\u0001"));
        Assert.Equal(0x400005, GodotKey.GetKey(0x400005, "x"));
    }
}
