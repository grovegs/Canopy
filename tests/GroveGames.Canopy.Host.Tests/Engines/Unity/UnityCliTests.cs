using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Engines.Unity;

namespace GroveGames.Canopy.Host.Tests.Engines.Unity;

public sealed class UnityCliTests : IDisposable
{
    private const string Editor = "66558 /Applications/Unity/Hub/Editor/6000.7.0f1/Unity.app/Contents/MacOS/Unity -projectpath /game -acceptSoftwareTermsForThisRunOnly -canopyHidden -useHub";
    private const string UsersEditor = "66558 /Applications/Unity/Hub/Editor/6000.7.0f1/Unity.app/Contents/MacOS/Unity -projectpath /game -useHub";
    private const string Worker = "66596 /Applications/Unity/Hub/Editor/6000.7.0f1/Unity.app/Contents/MacOS/Unity -adb2 -batchMode -noUpm -name AssetImportWorkerHW0 -projectPath /game";

    private const string CompileError = "Assets/Sample/CanopyBroken.cs(1,12): error CS1002: ; expected";
    private const string ObsoleteWarning = "Assets/Sample/OldApi.cs(2,96): warning CS0618: 'Rigidbody.velocity' is obsolete: 'Please use Rigidbody.linearVelocity instead. (UnityUpgradable) -> linearVelocity'";
    private const string UpdaterMark = "[API Updater] Updated Files:";

    private readonly string _root;

    public UnityCliTests()
    {
        _root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void ReadClose_Closed_IsClosed()
    {
        var result = UnityCli.ReadClose("""{"success":true,"command":"close","data":{"project":"/game","pid":66298,"closed":true,"method":"graceful","reason":"closed","unsaved":["Assets/A.unity"]},"errors":[],"warnings":[]}""");

        Assert.Equal(EngineStatus.Closed, result.Status);
    }

    [Theory]
    [InlineData("""{"success":true,"command":"recompile","data":{"status":"completed","failed":false,"errors":[]},"errors":[]}""", null)]
    [InlineData("""{"success":false,"command":"recompile","data":{"status":"completed","failed":true,"errors":[{"type":"compile-error","raw":"Assets/Bad.cs(1,20): error CS0246: The type"}]},"errors":[{"code":"CS0246","message":"The type"}]}""", "Assets/Bad.cs(1,20): error CS0246: The type")]
    [InlineData("""{"success":false,"command":"recompile","data":null,"errors":[{"code":"X","message":"Scripts still have compile errors"}]}""", "")]
    public void ReadCompileErrors_Answer_NamesThem(string output, string? expected)
    {
        Assert.Equal(expected, UnityCli.ReadCompileErrors(output));
    }

    [Fact]
    public void ReadClose_UnsavedScenes_NamesThem()
    {
        var result = UnityCli.ReadClose("""{"success":false,"command":"close","data":{"project":"/game","pid":66298,"closed":false,"method":"none","reason":"unsaved_changes","unsaved":["Assets/A.unity","Assets/B.unity"]},"errors":[{"code":"PROJECTS_CLOSE_UNSAVED_CHANGES","message":"The editor has unsaved changes."}],"warnings":[]}""");

        Assert.Equal(EngineStatus.Question, result.Status);
        Assert.Equal("Assets/A.unity\nAssets/B.unity", result.Details);
        Assert.Equal(["save", "discard"], result.Choices.Select(choice => choice.Value));
    }

    [Fact]
    public void ReadClose_Failed_OffersToForceIt()
    {
        var result = UnityCli.ReadClose("""{"success":false,"command":"close","data":null,"errors":[{"code":"X","message":"The editor did not exit."}],"warnings":[]}""");

        Assert.Equal(EngineStatus.Question, result.Status);
        Assert.StartsWith("The editor did not exit.", result.Details);
        Assert.Equal([string.Empty, "discard"], result.Choices.Select(choice => choice.Value));
    }

    [Theory]
    [InlineData("\"\"\n", "")]
    [InlineData("\"Assets/A.unity\\nAssets/B.prefab\"\n<claude-code-hint />\n", "Assets/A.unity\nAssets/B.prefab")]
    [InlineData("null\n", null)]
    [InlineData("\n", null)]
    [InlineData("", null)]
    public void ReadText_Answer_NamesFilesOrIsNullWhenBusy(string output, string? expected)
    {
        Assert.Equal(expected, UnityCli.ReadText(output));
    }

    [Theory]
    [InlineData("""{"success":false,"command":"close","data":{"project":"/game","closed":false,"reason":"unsaved_unverified"},"errors":[{"code":"X","message":"Couldn't check the editor."}]}""", true)]
    [InlineData("""{"success":false,"command":"close","data":{"project":"/game","closed":false,"reason":"unsaved_changes"},"errors":[]}""", false)]
    [InlineData("""{"success":false,"data":null,"errors":[]}""", false)]
    [InlineData("", false)]
    public void IsBusy_CloseAnswer_IsRecognised(string output, bool expected)
    {
        Assert.Equal(expected, UnityCli.IsBusy(output));
    }

    [Fact]
    public void ReadDialog_NothingWrong_IsNull()
    {
        Assert.Null(UnityCli.ReadDialog(["Assets/A.cs(1,1): warning CS0168: unused", ObsoleteWarning]));
    }

    [Fact]
    public void ReadDialog_CompileErrors_OffersTheAgentAndNamesEachOnce()
    {
        var result = UnityCli.ReadDialog([CompileError, CompileError, UpdaterMark]);

        Assert.Equal(EngineStatus.Question, result?.Status);
        Assert.Equal(CompileError, result?.Details);
        Assert.Equal(EngineChoiceKind.AskAgent, result?.Choices[0].Kind);
        Assert.Contains(CompileError, result?.Choices[0].Value);
    }

    [Fact]
    public void ReadDialog_OldApi_AsksBeforeAnyFileChanges()
    {
        var result = UnityCli.ReadDialog([ObsoleteWarning, UpdaterMark]);

        Assert.Equal(EngineStatus.Question, result?.Status);
        Assert.Equal(ObsoleteWarning, result?.Details);
        Assert.Equal([EngineChoiceKind.AskAgent, EngineChoiceKind.Answer], result?.Choices.Select(choice => choice.Kind));
    }

    [Fact]
    public void ReadOpenDialog_Dialog_OffersItsButtons()
    {
        var result = UnityCli.ReadOpenDialog("""{"id":"A1","texts":["Script Updating Consent","Update them?"],"buttons":["Yes","No"]}""");

        Assert.Equal("Unity asks: Script Updating Consent", result?.Text);
        Assert.Equal("Update them?", result?.Details);
        Assert.Equal(["Yes", "No"], result?.Choices.Select(choice => choice.Label));
        Assert.Equal(["A1 0", "A1 1"], result?.Choices.Select(choice => choice.Value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("broken")]
    [InlineData("[]")]
    [InlineData("""{"id":"A1","texts":[],"buttons":[]}""")]
    public void ReadOpenDialog_NotADialog_IsNull(string json)
    {
        Assert.Null(UnityCli.ReadOpenDialog(json));
    }

    [Theory]
    [InlineData("""{"success":true,"data":{},"errors":[]}""", null)]
    [InlineData("""{"success":false,"data":{},"errors":[{"code":"X","message":"It broke."}]}""", "It broke.")]
    [InlineData("", "The unity command gave no answer.")]
    [InlineData("[]", "The unity command gave no answer.")]
    public void ReadError_Answer_IsItsMessage(string output, string? expected)
    {
        Assert.Equal(expected, UnityCli.ReadError(output));
    }

    [Theory]
    [InlineData(Editor, "/game", true, true)]
    [InlineData(Editor, "/ga", true, false)]
    [InlineData(Editor, "/game-2", true, false)]
    [InlineData(UsersEditor, "/game", true, false)]
    [InlineData(UsersEditor, "/game", false, true)]
    [InlineData(Worker, "/game", false, false)]
    public void IsEditor_Process_IsRecognised(string arguments, string directory, bool isHidden, bool expected)
    {
        Assert.Equal(expected, UnityCli.IsEditor(arguments, directory, isHidden));
    }

    [Theory]
    [InlineData("101 \"C:\\Program Files\\Unity\\Hub\\Editor\\6000.7.0f1\\Editor\\Unity.exe\" -projectPath \"C:\\My Games\\Tower\" -batchmode -canopyHidden", "C:\\My Games\\Tower", true)]
    [InlineData("101 \"C:\\Unity\\Editor\\Unity.exe\" -projectPath C:\\Tower -canopyHidden", "C:\\Tower", true)]
    [InlineData("101 \"C:\\Unity\\Editor\\Unity.exe\" -projectPath \"C:\\My Games\\Tower 2\" -canopyHidden", "C:\\My Games\\Tower", false)]
    [InlineData("101 /home/me/Unity/Hub/Editor/6000.7.0f1/Editor/Unity -projectPath /home/me/tower -batchmode -canopyHidden", "/home/me/tower", true)]
    public void IsEditor_WindowsAndLinux_IsRecognised(string arguments, string directory, bool expected)
    {
        Assert.Equal(expected, UnityCli.IsEditor(arguments, directory, true));
    }

    [Fact]
    public void IsEditor_ProjectOpenedThroughLink_IsRecognised()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Links need a permission on Windows.");

        var folder = Directory.CreateTempSubdirectory("canopy -unity ");

        try
        {
            var project = folder.CreateSubdirectory("games").CreateSubdirectory("my -game").FullName;
            var other = folder.CreateSubdirectory("games").CreateSubdirectory("my").FullName;
            var link = Directory.CreateSymbolicLink(Path.Combine(folder.FullName, "link"), Path.Combine(folder.FullName, "games")).FullName;
            var editor = $"  101 /Applications/Unity.app/Contents/MacOS/Unity -projectpath {Path.Combine(link, "my -game")}";

            Assert.True(UnityCli.IsEditor($"{editor} -canopyHidden -logFile /log", project, true));
            Assert.True(UnityCli.IsEditor(editor, project, false));
            Assert.False(UnityCli.IsEditor(editor, folder.FullName, false));
            Assert.False(UnityCli.IsEditor($"  101 /Applications/Unity.app/Contents/MacOS/Unity -projectpath {link}", other, false));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void CountEditors_Processes_CountsEachEditorOnce()
    {
        string[] processes =
        [
            "  101 /Applications/Unity/Hub/Editor/6000.7.0f1/Unity.app/Contents/MacOS/Unity -projectPath /game -canopyHidden",
            "  102 /Applications/Unity/Hub/Editor/6000.7.0f1/Unity.app/Contents/MacOS/Unity -adb2 -batchMode -name AssetImportWorker0 -projectPath /game",
            "  103 /Users/me/My Editors/Unity.app/Contents/MacOS/Unity -projectpath /other",
            "  104 /bin/sh -c /Applications/Unity.app/Contents/MacOS/Unity -batchMode",
            "  105 /Applications/Unity Hub.app/Contents/MacOS/Unity Hub",
            "  106 /Applications/Unity.app/Contents/MacOS/UnityShaderCompiler",
            "",
        ];

        Assert.Equal(2, UnityCli.CountEditors(processes, []));
        Assert.Equal(3, UnityCli.CountEditors(processes, ["/game", "/third"]));
    }

    [Fact]
    public void CountEditors_WindowsAndLinux_CountsEachEditorOnce()
    {
        string[] processes =
        [
            "101 \"C:\\Program Files\\Unity\\Hub\\Editor\\6000.7.0f1\\Editor\\Unity.exe\" -projectPath \"C:\\game\"",
            "102 \"C:\\Program Files\\Unity\\Hub\\Editor\\6000.7.0f1\\Editor\\Unity.exe\" -adb2 -batchMode -projectPath \"C:\\game\"",
            "103 C:\\Unity\\Editor\\Unity.exe",
            "  104 /home/me/Unity/Hub/Editor/6000.7.0f1/Editor/Unity -projectPath /game -batchmode",
            "  105 /home/me/Unity/Hub/Editor/6000.7.0f1/Editor/Data/Tools/UnityShaderCompiler -projectPath /game",
            "  106 /home/me/.unity/bin/unity open /game --batchmode",
        ];

        Assert.Equal(3, UnityCli.CountEditors(processes, []));
    }

    [Fact]
    public async Task OpenAsync_WithoutPackage_AsksAndChangesNothing()
    {
        const string manifest = """{"dependencies":{}}""";
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "Packages")).FullName, "manifest.json");
        File.WriteAllText(path, manifest);

        var result = await new UnityCli(_root, TimeProvider.System).OpenAsync(_root, string.Empty, TestContext.Current.CancellationToken);

        Assert.Equal(EngineStatus.Question, result.Status);
        Assert.Equal("Add the package", Assert.Single(result.Choices).Label);
        Assert.Equal(manifest, File.ReadAllText(path));
    }

    [Fact]
    public async Task OpenAsync_ManifestThatCannotBeRead_NamesTheAddress()
    {
        var unity = new UnityCli(_root, TimeProvider.System);
        var question = await unity.OpenAsync(_root, string.Empty, TestContext.Current.CancellationToken);

        var result = await unity.OpenAsync(_root, Assert.Single(question.Choices).Value, TestContext.Current.CancellationToken);

        Assert.Equal(EngineStatus.Failed, result.Status);
        Assert.Contains("https://github.com/grovegs/Canopy.git", result.Details);
    }

    [Fact]
    public void SetBackupsAside_AfterACrash_KeepsTheScenesElsewhere()
    {
        var backups = Directory.CreateDirectory(Path.Combine(_root, "Temp", "__Backupscenes")).FullName;
        File.WriteAllText(Path.Combine(backups, "0.backup"), "scene");
        var destination = Path.Combine(_root, "recovered");

        UnityCli.SetBackupsAside(_root, destination);

        Assert.False(Directory.Exists(backups));
        Assert.Equal("scene", File.ReadAllText(Path.Combine(destination, "0.backup")));
    }

    [Fact]
    public void GetInstructions_Project_NamesItsPathAndLog()
    {
        var instructions = new UnityCli(_root, TimeProvider.System).GetInstructions("/game");

        Assert.Contains("--project-path \"/game\"", instructions);
        Assert.Contains("console.log", instructions);
        Assert.DoesNotContain("engine.log", instructions);
        Assert.DoesNotContain("PROJECT", instructions);
        Assert.DoesNotContain("LOG", instructions);
    }
}
