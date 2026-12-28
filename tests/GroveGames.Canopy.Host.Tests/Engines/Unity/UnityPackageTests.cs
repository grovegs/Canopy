using System.Text;
using GroveGames.Canopy.Host.Engines.Unity;

namespace GroveGames.Canopy.Host.Tests.Engines.Unity;

public sealed class UnityPackageTests : IDisposable
{
    private const string Address = "https://example.com/canopy.git#upm/v1.2.3";
    private const string Line = "\"com.grovegames.canopy\": \"" + Address + "\"";

    private readonly string _root;

    public UnityPackageTests()
    {
        _root = Directory.CreateTempSubdirectory("canopy").FullName;
    }

    public void Dispose()
    {
        Directory.Delete(_root, true);
    }

    [Theory]
    [InlineData("1.2.3", "https://github.com/grovegs/Canopy.git#upm/v1.2.3")]
    [InlineData("1.2.3-dev+0a1b2c", "https://github.com/grovegs/Canopy.git#upm/v1.2.3-dev")]
    [InlineData("0.0.0+0a1b2c", "https://github.com/grovegs/Canopy.git?path=src/GroveGames.Canopy.Unity/Packages/com.grovegames.canopy")]
    [InlineData("0.0.0-check", "https://github.com/grovegs/Canopy.git?path=src/GroveGames.Canopy.Unity/Packages/com.grovegames.canopy")]
    public void GetAddress_Version_LeadsToItsTag(string version, string expected)
    {
        Assert.Equal(expected, UnityPackage.GetAddress(version));
    }

    [Theory]
    [InlineData("""{"dependencies":{"com.grovegames.canopy":"0.1.0"}}""", true)]
    [InlineData("""{"dependencies":{}}""", false)]
    [InlineData("broken", false)]
    public void IsIn_Manifest_IsRead(string manifest, bool expected)
    {
        WriteManifest(manifest);

        Assert.Equal(expected, UnityPackage.IsIn(_root));
    }

    [Theory]
    [InlineData("{\n  \"dependencies\": {\n    \"a\": \"1\"\n  }\n}\n", "{\n  \"dependencies\": {\n    " + Line + ",\n    \"a\": \"1\"\n  }\n}\n")]
    [InlineData("{\r\n\t\"dependencies\": {\r\n\t\t\"a\": \"1\"\r\n\t}\r\n}", "{\r\n\t\"dependencies\": {\r\n\t\t" + Line + ",\r\n\t\t\"a\": \"1\"\r\n\t}\r\n}")]
    [InlineData("{\n  \"dependencies\": {}\n}", "{\n  \"dependencies\": {\n    " + Line + "\n  }\n}")]
    [InlineData("{\n  \"dependencies\": {\n  }\n}", "{\n  \"dependencies\": {\n    " + Line + "\n  }\n}")]
    [InlineData("{\"x\":{\"dependencies\":{}},\"dependencies\":{\"a\":\"1\"}}", "{\"x\":{\"dependencies\":{}},\"dependencies\":{" + Line + ",\"a\":\"1\"}}")]
    [InlineData("\uFEFF{\"dependencies\":{\"é\":\"1\"}}", "\uFEFF{\"dependencies\":{" + Line + ",\"é\":\"1\"}}")]
    public void TryAdd_Manifest_ChangesOnlyOneLine(string manifest, string expected)
    {
        var path = WriteManifest(manifest);

        Assert.True(UnityPackage.TryAdd(_root, Address));

        Assert.Equal(expected, Encoding.UTF8.GetString(File.ReadAllBytes(path)));
        Assert.True(UnityPackage.IsIn(_root));
    }

    [Theory]
    [InlineData("broken")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"dependencies":[]}""")]
    [InlineData("""{"dependencies":{"a":"1"}""")]
    public void TryAdd_ManifestItCannotRead_LeavesItAlone(string manifest)
    {
        var path = WriteManifest(manifest);

        Assert.False(UnityPackage.TryAdd(_root, Address));

        Assert.Equal(manifest, File.ReadAllText(path));
    }

    [Fact]
    public void TryAdd_WithoutManifest_ReturnsFalse()
    {
        Assert.False(UnityPackage.TryAdd(_root, Address));
    }

    private string WriteManifest(string manifest)
    {
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "Packages")).FullName, "manifest.json");
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes(manifest));
        return path;
    }
}
