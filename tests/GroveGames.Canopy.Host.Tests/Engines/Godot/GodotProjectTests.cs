using GroveGames.Canopy.Host.Engines.Godot;

namespace GroveGames.Canopy.Host.Tests.Engines.Godot;

public sealed class GodotProjectTests : IDisposable
{
    private readonly string _directory;

    public GodotProjectTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private GodotProject Create(string text)
    {
        File.WriteAllText(Path.Combine(_directory, GodotProject.FileName), text);
        return new GodotProject(_directory);
    }

    [Fact]
    public void Icon_ImageOfTheProject_IsItsFile()
    {
        var icon = Path.Combine(_directory, "art.png");
        File.WriteAllText(icon, string.Empty);

        Assert.Equal(icon, Create("[application]\nconfig/icon=\"res://art.png\"\n").Icon);
        Assert.Null(Create("config/icon=\"res://missing.png\"").Icon);
        Assert.Null(Create("config/icon=\"res://../art.png\"").Icon);
        Assert.Null(Create("config/icon=\"uid://abc\"").Icon);
    }

    [Fact]
    public void UsesCSharp_Features_Decide()
    {
        Assert.True(Create("config/features=PackedStringArray(\"4.8\", \"C#\", \"Forward Plus\")").UsesCSharp);
        Assert.False(Create("config/features=PackedStringArray(\"4.8\")\nconfig/name=\"C#\"").UsesCSharp);
        Assert.False(new GodotProject(Path.Combine(_directory, "none")).UsesCSharp);
    }

    [Fact]
    public void BuildPath_AssemblyName_WinsOverTheNameOfTheGame()
    {
        Assert.EndsWith("My Game.csproj", Create("config/name=\"My Game\"").BuildPath);
        Assert.EndsWith("MyGame.csproj", Create("config/name=\"My Game\"\n[dotnet]\nproject/assembly_name=\"MyGame\"").BuildPath);
    }

    [Theory]
    [InlineData("main.gd", true)]
    [InlineData("scenes/level.tscn", true)]
    [InlineData("project.godot", true)]
    [InlineData("icon.svg.import", false)]
    [InlineData("main.gd.uid", false)]
    [InlineData("Player.cs", true)]
    [InlineData(".godot/imported/icon.ctex", false)]
    [InlineData("addons/.cache/file.gd", false)]
    [InlineData(".godot/mono/temp/bin/Debug/Game.dll", false)]
    [InlineData("tests/obj/project.assets.json", false)]
    public void IsSource_Path_IsWhatTheGameIsMadeOf(string path, bool expected)
    {
        Assert.Equal(expected, GodotProject.IsSource(path));
    }

    [Fact]
    public void FindApplication_SeveralVersions_TakesTheNewestThatRunsTheProject()
    {
        foreach (var name in new[] { "Godot_v4.6.app", "Godot_v4.8.app", "Godot_mono_v4.7.app" })
        {
            var program = Path.Combine(_directory, name, "Contents", "MacOS");
            Directory.CreateDirectory(program);
            File.WriteAllText(Path.Combine(program, "Godot"), string.Empty);
        }

        string[] folders = [Path.Combine(_directory, "none"), _directory];

        Assert.Contains("Godot_v4.8.app", GodotEditor.FindApplication(folders, usesCSharp: false));
        Assert.Contains("Godot_mono_v4.7.app", GodotEditor.FindApplication(folders, usesCSharp: true));
    }
}
