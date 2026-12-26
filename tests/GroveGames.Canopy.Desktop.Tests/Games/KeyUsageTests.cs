using Avalonia.Input;
using GroveGames.Canopy.Desktop.Games;

namespace GroveGames.Canopy.Desktop.Tests.Games;

public sealed class KeyUsageTests
{
    [Theory]
    [InlineData(PhysicalKey.A, 0x04)]
    [InlineData(PhysicalKey.W, 0x1A)]
    [InlineData(PhysicalKey.Z, 0x1D)]
    [InlineData(PhysicalKey.Digit1, 0x1E)]
    [InlineData(PhysicalKey.Digit9, 0x26)]
    [InlineData(PhysicalKey.Digit0, 0x27)]
    [InlineData(PhysicalKey.F1, 0x3A)]
    [InlineData(PhysicalKey.F12, 0x45)]
    [InlineData(PhysicalKey.Space, 0x2C)]
    [InlineData(PhysicalKey.ArrowUp, 0x52)]
    [InlineData(PhysicalKey.ShiftLeft, 0xE1)]
    [InlineData(PhysicalKey.MetaLeft, 0)]
    public void Get_PhysicalKey_IsItsHidUsage(PhysicalKey key, int expected)
    {
        Assert.Equal(expected, KeyUsage.Get(key));
    }

    [Fact]
    public void Get_AllKeys_NoTwoShareAUsage()
    {
        var usages = Enum.GetValues<PhysicalKey>().Select(KeyUsage.Get).Where(u => u != 0).ToList();

        Assert.Equal(usages.Count, usages.Distinct().Count());
    }
}
