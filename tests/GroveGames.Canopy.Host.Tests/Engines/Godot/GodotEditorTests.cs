using GroveGames.Canopy.Host.Engines.Godot;

namespace GroveGames.Canopy.Host.Tests.Engines.Godot;

public sealed class GodotEditorTests : IDisposable
{
    private readonly string _root;
    private readonly string _project;

    public GodotEditorTests()
    {
        _root = Directory.CreateTempSubdirectory("canopy-").FullName;
        _project = Path.Combine(_root, "Game");
        Directory.CreateDirectory(_project);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    private string AddFile(params ReadOnlySpan<string> parts)
    {
        var path = Path.Combine([_root, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    private void RememberEditor(string path)
    {
        var file = AddFile("Game", ".godot", "editor", "project_metadata.cfg");
        File.WriteAllText(file, $"[editor_metadata]\n\nexecutable_path=\"{path.Replace('\\', '/')}\"\nuse_advanced_connections=false\n");
    }

    [Fact]
    public void FindLastUsed_ProjectOpenedInGodot_IsThatGodot()
    {
        var editor = AddFile("Tools", "Godot_v4.8-stable_win64.exe");
        RememberEditor(editor);

        Assert.Equal(editor.Replace('\\', '/'), GodotEditor.FindLastUsed(_project));
    }

    [Fact]
    public void FindLastUsed_NeverOpened_IsNothing()
    {
        Assert.Null(GodotEditor.FindLastUsed(_project));
    }

    [Theory]
    [InlineData("Tools", "other.exe")]
    [InlineData("Game", "godot.exe")]
    public void FindLastUsed_NotGodotOrInsideTheProject_IsNothing(string folder, string name)
    {
        RememberEditor(AddFile(folder, name));

        Assert.Null(GodotEditor.FindLastUsed(_project));
    }

    [Theory]
    [InlineData("godot")]
    [InlineData("//server/share/godot.exe")]
    public void FindLastUsed_NotOnThisComputer_IsNothing(string path)
    {
        RememberEditor(path);

        Assert.Null(GodotEditor.FindLastUsed(_project));
    }

    [Fact]
    public void FindProgram_SeveralVersions_IsTheNewest()
    {
        AddFile("Downloads", "Godot_v4.6-stable_linux.x86_64");
        AddFile("Downloads", "Godot_v4.8-stable_linux.x86_64.zip");
        AddFile("Downloads", "Godot_v4.8-stable_win64_console.exe");
        var newest = AddFile("Downloads", "Godot_v4.7-stable_win64.exe", "Godot_v4.7-stable_win64.exe");

        Assert.Equal(newest, GodotEditor.FindProgram([Path.Combine(_root, "missing"), Path.Combine(_root, "Downloads")], usesCSharp: false));
    }

    [Fact]
    public void FindProgram_CSharp_IsTheDotNetEdition()
    {
        AddFile("Downloads", "Godot_v4.8-stable_win64.exe");
        var dotnet = AddFile("Downloads", "Godot_v4.6-stable_mono_win64", "Godot_v4.6-stable_mono_win64.exe");

        Assert.Equal(dotnet, GodotEditor.FindProgram([Path.Combine(_root, "Downloads")], usesCSharp: true));
    }
}
