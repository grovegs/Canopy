using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Host.Tests.Remote;

public sealed class PairingLinkTests
{
    private static readonly string s_fingerprint = new('k', 43);

    [Fact]
    public void TryParse_OwnText_GivesTheSameLink()
    {
        var link = new PairingLink(s_fingerprint, "secret", [new Uri("ws://192.168.1.5:47810/"), new Uri("wss://a-b.example.com/")]);

        Assert.True(PairingLink.TryParse($"  {link}\n", out var parsed));

        Assert.Equal(link.Fingerprint, parsed.Fingerprint);
        Assert.Equal(link.Secret, parsed.Secret);
        Assert.Equal(link.Addresses, parsed.Addresses);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://example.com/")]
    [InlineData("canopy://pair?")]
    [InlineData("canopy://pair?k=short&s=secret&a=ws%3A%2F%2Fhost%2F")]
    [InlineData("canopy://pair?k=kkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkk&s=&a=ws%3A%2F%2Fhost%2F")]
    [InlineData("canopy://pair?k=kkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkk&s=secret")]
    [InlineData("canopy://pair?k=kkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkk&s=secret&a=file%3A%2F%2F%2Fetc%2Fpasswd")]
    public void TryParse_AnythingElse_ReturnsFalse(string? text)
    {
        Assert.False(PairingLink.TryParse(text, out _));
    }
}
