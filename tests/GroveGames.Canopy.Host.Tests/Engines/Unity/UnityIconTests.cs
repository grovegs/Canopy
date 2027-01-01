using GroveGames.Canopy.Host.Engines.Unity;

namespace GroveGames.Canopy.Host.Tests.Engines.Unity;

public sealed class UnityIconTests : IDisposable
{
    private const string DefaultGuid = "5e1ca882b293047d1a1e147d0920a859";
    private const string PhoneGuid = "3f6e01abe921e4d8b8e3f53ff1e1258a";

    private const string DefaultIcon = $$"""
          m_BuildTargetIcons:
          - m_BuildTarget: 
            m_Icons:
            - serializedVersion: 2
              m_Icon: {fileID: 2800000, guid: {{DefaultGuid}}, type: 3}
              m_Width: 128
        """;

    private const string PhoneIcon = $$"""
          m_BuildTargetPlatformIcons:
          - m_BuildTarget: iPhone
            m_Icons:
            - m_Textures:
              - {fileID: 2800000, guid: {{PhoneGuid}}, type: 3}
              m_Width: 180
          m_BuildTargetBatching: []
          otherTexture: {fileID: 2800000, guid: 00000000000000000000000000000001, type: 3}
        """;

    private readonly string _root;

    public UnityIconTests()
    {
        _root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        Directory.CreateDirectory(Path.Combine(_root, "ProjectSettings"));
        Directory.CreateDirectory(Path.Combine(_root, "Assets", "Icons"));
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    private void WriteSettings(string text)
    {
        File.WriteAllText(Path.Combine(_root, "ProjectSettings", "ProjectSettings.asset"), "PlayerSettings:\n" + text);
    }

    private string WriteAsset(string name, string guid)
    {
        var path = Path.Combine(_root, "Assets", "Icons", name);
        File.WriteAllText(path + ".meta", $"fileFormatVersion: 2\nguid: {guid}\nTextureImporter:\n");
        return path;
    }

    [Fact]
    public void Find_DefaultAndPlatformIcon_PrefersTheDefault()
    {
        WriteSettings($"{DefaultIcon}\n{PhoneIcon}");
        WriteAsset("A.png", PhoneGuid);
        var expected = WriteAsset("B.png", DefaultGuid);

        Assert.Equal(expected, UnityIcon.Find(_root));
    }

    [Fact]
    public void Find_DefaultIsNotAnImageCanopyReads_UsesThePlatformIcon()
    {
        WriteSettings($"{DefaultIcon}\n{PhoneIcon}");
        WriteAsset("B.psd", DefaultGuid);
        var expected = WriteAsset("A.png", PhoneGuid);

        Assert.Equal(expected, UnityIcon.Find(_root));
    }

    [Fact]
    public void Find_NoIcon_IsNull()
    {
        WriteSettings("  m_BuildTargetIcons: []\n  m_BuildTargetPlatformIcons: []\n  m_BuildTargetBatching: []");

        Assert.Null(UnityIcon.Find(_root));
    }

    [Fact]
    public void Find_NoSettings_IsNull()
    {
        Assert.Null(UnityIcon.Find(_root));
    }

    [Fact]
    public void FindAround_FolderInsideAProject_UsesTheIconOfTheProject()
    {
        WriteSettings(DefaultIcon);
        var expected = WriteAsset("A.png", DefaultGuid);
        var game = Directory.CreateDirectory(Path.Combine(_root, "Assets", "StreamingAssets", "Game")).FullName;

        Assert.Equal(expected, UnityIcon.FindAround(game));
    }

    [Fact]
    public void FindAround_AnotherRepositoryInsideAProject_IsNull()
    {
        WriteSettings(DefaultIcon);
        WriteAsset("A.png", DefaultGuid);
        var game = Path.Combine(_root, "Other", "Game");
        Directory.CreateDirectory(game);
        Directory.CreateDirectory(Path.Combine(_root, "Other", ".git"));

        Assert.Null(UnityIcon.FindAround(game));
    }

    [Fact]
    public void ReadGuids_TexturesAfterTheIcons_AreIgnored()
    {
        Assert.Equal([DefaultGuid, PhoneGuid], UnityIcon.ReadGuids($"{DefaultIcon}\n{PhoneIcon}".Split('\n')));
    }
}
