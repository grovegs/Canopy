using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Host.Tests.Remote;

public sealed class RemotePeersFileTests : IDisposable
{
    private readonly string _directory;
    private readonly string _path;

    public RemotePeersFileTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        _path = Path.Combine(_directory, "remote", "devices.json");
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private static RemotePeer Peer(string fingerprint, string name)
    {
        return new RemotePeer(fingerprint, name, DateTimeOffset.UnixEpoch, ["ws://host/"]);
    }

    [Fact]
    public void Set_NewAndKnownPeer_KeepsOneOfEachAfterReload()
    {
        var file = new RemotePeersFile(_path);
        file.Set(Peer("a", "Old name"));
        file.Set(Peer("b", "Tablet"));
        file.Set(Peer("a", "New name"));

        var peers = new RemotePeersFile(_path).Peers;

        Assert.Equal(["New name", "Tablet"], peers.Select(peer => peer.Name));
        Assert.Equal(["ws://host/"], peers[0].Addresses);
    }

    [Fact]
    public void Remove_KnownPeer_IsGoneAfterReload()
    {
        var file = new RemotePeersFile(_path);
        file.Set(Peer("a", "Notebook"));

        file.Remove("a");

        Assert.False(file.Contains("a"));
        Assert.Empty(new RemotePeersFile(_path).Peers);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ broken")]
    [InlineData("null")]
    [InlineData("[null, {}]")]
    public void Peers_BrokenFile_LetsNobodyIn(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, content);

        Assert.Empty(new RemotePeersFile(_path).Peers);
    }
}
