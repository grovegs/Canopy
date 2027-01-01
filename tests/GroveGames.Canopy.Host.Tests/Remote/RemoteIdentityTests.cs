using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Host.Tests.Remote;

public sealed class RemoteIdentityTests : IDisposable
{
    private readonly string _directory;

    public RemoteIdentityTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void Load_Twice_IsTheSameIdentity()
    {
        using var first = RemoteIdentity.Load(_directory);
        using var second = RemoteIdentity.Load(_directory);

        Assert.Equal(43, first.Fingerprint.Length);
        Assert.Equal(first.Fingerprint, second.Fingerprint);
        Assert.True(second.Certificate.HasPrivateKey);
    }

    [Fact]
    public void Load_BrokenFile_MakesANewIdentity()
    {
        File.WriteAllText(Path.Combine(_directory, "identity.pem"), "broken");

        using var identity = RemoteIdentity.Load(_directory);

        Assert.Equal(43, identity.Fingerprint.Length);
    }

    [Fact]
    public void Load_FirstTime_KeepsTheKeyForThisUserOnly()
    {
        using var identity = RemoteIdentity.Load(_directory);

        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(_directory, "identity.pem")));
        }
    }
}
