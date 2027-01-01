using System.Diagnostics;
using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Engines.Godot;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Engines.Godot;

public sealed class GodotEngineTests : IAsyncLifetime
{
    private const string Settings = """
        config_version=5
        [application]
        config/name="Canopy Test"
        run/main_scene="res://main.tscn"
        [autoload]
        State="*res://state.gd"
        [audio]
        driver/driver="Dummy"
        [rendering]
        rendering_device/driver.windows="d3d12"
        [display]
        window/size/viewport_width=320
        window/size/viewport_height=200
        """;

    private const string Scene = """
        [gd_scene load_steps=2 format=3]
        [ext_resource type="Script" path="res://main.gd" id="1"]
        [node name="Main" type="Node2D"]
        script = ExtResource("1")
        """;

    private const string Script = """
        extends Node2D
        var keys := 0
        func _ready() -> void:
            print("version 1 ", State.word)
            get_window().size_changed.connect(func() -> void: print("size ", get_window().size))
        func _process(_delta: float) -> void:
            queue_redraw()
        func _draw() -> void:
            draw_rect(Rect2(0, 0, 4000, 4000), Color(randf(), randf(), randf()))
        func _input(event: InputEvent) -> void:
            if event is InputEventMouseButton:
                print("button ", event.button_index, " ", event.pressed, " ", event.position.round())
            if event is InputEventKey:
                keys += 1
                print("key ", OS.get_keycode_string(event.physical_keycode), " ", event.pressed, " ", event.unicode, " as number ", keys)
                if event.physical_keycode == KEY_X:
                    var nothing: Node = null
                    nothing.free()
                if event.physical_keycode == KEY_Q:
                    get_tree().quit()
                if event.physical_keycode == KEY_C:
                    push_error("it broke")
                    get_tree().quit(3)
        func _notification(what: int) -> void:
            if what == NOTIFICATION_WM_CLOSE_REQUEST:
                FileAccess.open("res://.closed", FileAccess.WRITE).store_string("yes")
        """;

    private readonly string _directory;
    private readonly string _data;
    private readonly string? _editor;
    private readonly GodotEngine _engine;
    private readonly IGameStream _stream;
    private byte[] _frame;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public GodotEngineTests()
    {
        var root = Path.Combine(OperatingSystem.IsWindows() ? Path.GetTempPath() : "/tmp", "canopy-" + Path.GetRandomFileName()[..6]);
        _directory = Path.Combine(root, "Game");
        _data = Path.Combine(root, "data");
        Directory.CreateDirectory(_directory);
        Write("project.godot", Settings);
        Write("main.tscn", Scene);
        Write("main.gd", Script);
        Write("state.gd", "extends Node\nvar word := \"hello\"\n");
        _editor = Environment.GetEnvironmentVariable("CANOPY_GODOT") ?? GodotEditor.FindApplication(["/Applications"], usesCSharp: false);
        _engine = new GodotEngine(_data, _editor, TimeProvider.System);
        _stream = _engine.GetStream(_directory)!;
        _frame = [];
    }

    public ValueTask InitializeAsync()
    {
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _engine.CloseAsync(_directory, string.Empty, CancellationToken.None);
        Directory.Delete(Path.GetDirectoryName(_directory)!, recursive: true);
    }

    private void Write(string name, string text)
    {
        File.WriteAllText(Path.Combine(_directory, name), text.Replace("    ", "\t"));
    }

    private async Task OpenAsync()
    {
        Assert.SkipUnless(_editor is not null, "There is no Godot.");
        _stream.SetView(300, 200, 2);
        var result = await _engine.OpenAsync(_directory, string.Empty, Token);
        Assert.True(result.Status == EngineStatus.Open, result.Details);
        await WaitForLogAsync("version 1 hello");
        await WaitForAsync(() => _stream.IsRunning, ReadLog);
    }

    private string ReadLog()
    {
        using var reader = new StreamReader(new FileStream(new Project(_directory, _data).EngineLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    private Task WaitForLogAsync(string text)
    {
        return WaitForAsync(() => ReadLog().Contains(text), () => $"Wanted \"{text}\" in: {ReadLog()}");
    }

    private Task WaitForFrameAsync(GameSize size)
    {
        var last = default(GameSize);
        return WaitForAsync(() => _stream.TryTakeFrame(ref _frame, out var length) && (last = ReadSize(_frame.AsSpan(0, length))) == size, () => $"Wanted {size}, got {last}.");
    }

    private static GameSize ReadSize(ReadOnlySpan<byte> frame)
    {
        return Nv12Picture.TryRead(frame, out var width, out var height, out _) ? new GameSize(width, height) : default;
    }

    private static async Task<int> WaitUntilStillAsync(Func<int> count)
    {
        var watch = Stopwatch.StartNew();

        while (true)
        {
            var before = count();
            await Task.Delay(500, Token);

            if (count() == before)
            {
                return before;
            }

            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), "It never stopped.");
        }
    }

    private static async Task WaitForAsync(Func<bool> condition, Func<string>? describe = null)
    {
        var watch = Stopwatch.StartNew();

        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), "Timed out. " + describe?.Invoke());
            await Task.Delay(10, Token);
        }
    }

    [Fact]
    public async Task Open_Project_SendsFramesUntilItIsPausedOrClosed()
    {
        await OpenAsync();
        await WaitForFrameAsync(new GameSize(600, 400));
        var frames = 0;
        _stream.FrameReady += () => Interlocked.Increment(ref frames);
        await WaitForAsync(() => Volatile.Read(ref frames) > 20);

        _stream.SetPaused(true);
        var paused = await WaitUntilStillAsync(() => Volatile.Read(ref frames));
        _stream.SetPaused(false);
        await WaitForAsync(() => Volatile.Read(ref frames) > paused + 10);

        var waiting = _engine.WaitAsync(_directory, EngineStatus.Open, Token);
        await _engine.CloseAsync(_directory, string.Empty, Token);
        Assert.Equal(EngineStatus.Closed, (await waiting).Status);
        Assert.False(_stream.IsRunning);
        Assert.True(File.Exists(Path.Combine(_directory, ".closed")));
    }

    [Theory]
    [InlineData("forward_plus")]
    [InlineData("mobile")]
    [InlineData("gl_compatibility")]
    public async Task Frame_OfEveryRenderer_HasTheColorsOfTheGame(string renderer)
    {
        Write("project.godot", Settings + $"\n[rendering]\nrenderer/rendering_method=\"{renderer}\"\n");
        Write("main.gd", Script.Replace("Color(randf(), randf(), randf())", "Color8(232, 160, 96 + Engine.get_frames_drawn() % 2)"));
        await OpenAsync();
        await WaitForFrameAsync(new GameSize(600, 400));

        Assert.True(Nv12Picture.TryRead(_frame, out _, out _, out var stride));
        var light = _frame[Nv12Picture.HeaderSize + 200 * stride + 300];
        var color = _frame.AsSpan(Nv12Picture.HeaderSize + (400 + 100) * stride + 300, 2);

        Assert.InRange(light, 164, 168);
        Assert.InRange(color[0], 86, 90);
        Assert.InRange(color[1], 163, 167);
    }

    [Fact]
    public async Task Frames_InALargeWindow_ArriveSixtyTimesASecond()
    {
        Assert.SkipWhen(Environment.GetEnvironmentVariable("CI") is not null, "There is no graphics card.");
        await OpenAsync();
        _stream.SetView(1600, 1000, 1);
        await WaitForFrameAsync(new GameSize(1600, 1000));
        var frames = 0;
        _stream.FrameReady += () => Interlocked.Increment(ref frames);
        await Task.Delay(500, Token);
        var before = Volatile.Read(ref frames);
        var watch = Stopwatch.StartNew();

        await Task.Delay(2000, Token);

        Assert.InRange((Volatile.Read(ref frames) - before) / watch.Elapsed.TotalSeconds, 57, 63);
    }

    [Fact]
    public async Task Run_RestartAndErrors_StartTheGameAgainAndTellWhatIsWrong()
    {
        await OpenAsync();
        _stream.SendKey(0x05, "b", true);
        await WaitForLogAsync("key B true");
        Assert.Equal("The game has no errors.", await _engine.RunAsync(_directory, "errors", Token));

        Assert.Equal("The game starts again.", await _engine.RunAsync(_directory, "restart", Token));

        await WaitForAsync(() => ReadLog() is var log && log.Contains("version 1") && !log.Contains("key B true"));
    }

    [Fact]
    public async Task Input_InTheGame_ArrivesInOrderWhereItWasMeant()
    {
        await _engine.ResizeAsync(_directory, new GameSize(320, 200), Token);
        await OpenAsync();
        await WaitForFrameAsync(new GameSize(320, 200));

        for (var i = 0; i < 200; i++)
        {
            _stream.SendKey((ushort)(0x1E + i % 9), string.Empty, i % 2 == 0);
        }

        _stream.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Right, 0.5, 0.25);
        _stream.SendPointer(GamePointerPhase.Released, GamePointerButton.Right, 0.5, 0.25);
        _stream.SendKey(0x1A, "w", true);
        _stream.SendKey(0x50, string.Empty, true);
        _stream.ResetInput();
        _stream.SendScroll(0, -1);

        await WaitForLogAsync("button 5 false");
        var log = ReadLog();
        Assert.Equal(Enumerable.Range(0, 200).Select(i => $"key {1 + i % 9} {(i % 2 == 0 ? "true" : "false")} 0 as number {i + 1}"), log.Split('\n').Where(line => line.StartsWith("key ")).Take(200));
        Assert.True(log.IndexOf("button 2 true (160.0, 50.0)") is > 0 and var pressed && pressed < log.IndexOf("button 2 false (160.0, 50.0)"), log);
        Assert.True(log.IndexOf("key W true 119") < log.IndexOf("key W false 0"), log);
        Assert.Contains("key Left false 0", log);
    }

    [Fact]
    public async Task Resize_WhileTheGameRuns_ChangesTheWindow()
    {
        await OpenAsync();
        await _engine.ResizeAsync(_directory, new GameSize(1080, 1920), Token);
        await WaitForFrameAsync(new GameSize(1080, 1920));

        await _engine.ResizeAsync(_directory, default, Token);
        await WaitForFrameAsync(new GameSize(600, 400));
    }

    [Fact]
    public async Task ChangedFile_RunsTheGameAgain()
    {
        await OpenAsync();

        Write("main.gd", Script.Replace("version 1", "version 2"));

        await WaitForLogAsync("version 2 hello");
        Assert.DoesNotContain("version 1", ReadLog());
        Assert.True(_stream.IsRunning);
    }

    [Fact]
    public async Task Error_InTheGame_IsInTheLogAndTheGameGoesOn()
    {
        await OpenAsync();

        _stream.SendKey(0x1B, "x", true);
        _stream.SendKey(0x05, "b", true);

        await WaitForLogAsync("key B true");
        Assert.Contains("SCRIPT ERROR", ReadLog());
    }

    [Fact]
    public async Task End_OfTheGame_AsksBeforeItRunsAgain()
    {
        await OpenAsync();
        _stream.SendKey(0x14, "q", true);

        var question = await _engine.WaitAsync(_directory, EngineStatus.Open, Token);
        Assert.Equal((EngineStatus.Question, "The game ended."), (question.Status, question.Text));
        Assert.False(_stream.IsRunning);
        await _engine.AnswerAsync(_directory, question.Choices[0].Value, Token);

        Assert.Equal(EngineStatus.Open, (await _engine.WaitAsync(_directory, EngineStatus.Question, Token)).Status);
        await WaitForAsync(() => _stream.IsRunning, ReadLog);

        _stream.SendKey(0x06, "c", true);
        question = await _engine.WaitAsync(_directory, EngineStatus.Open, Token);
        Assert.Equal("The game stopped.", question.Text);
        Assert.Contains("it broke", question.Details);
        Assert.Equal([EngineChoiceKind.AskAgent, EngineChoiceKind.Answer], question.Choices.Select(choice => choice.Kind));
    }

    [Fact]
    public async Task CSharp_BuildFails_AsksAndRunsOnceItIsFixed()
    {
        var editor = Environment.GetEnvironmentVariable("CANOPY_GODOT_CSHARP") ?? GodotEditor.FindApplication(["/Applications"], usesCSharp: true);
        Assert.SkipUnless(editor is not null, "There is no Godot for C#.");
        const string Code = "public partial class Main : Godot.Node2D { public override void _Ready() { Godot.GD.Print(\"csharp\"); } }";
        Write("project.godot", Settings + "\nconfig/features=PackedStringArray(\"4.8\", \"C#\")\n[dotnet]\nproject/assembly_name=\"Game\"\n");
        Write("main.tscn", Scene.Replace("main.gd", "Main.cs"));
        Write("Game.csproj", "<Project Sdk=\"Godot.NET.Sdk/4.8.0\"><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDynamicLoading>true</EnableDynamicLoading></PropertyGroup></Project>");
        Write("Main.cs", Code.Replace("Print", "Prnt"));
        var engine = new GodotEngine(_data, editor, TimeProvider.System);

        try
        {
            await engine.OpenAsync(_directory, string.Empty, Token);
            var question = await engine.WaitAsync(_directory, EngineStatus.Open, Token);
            Assert.Equal("The C# code does not build.", question.Text);
            Assert.Contains("Prnt", question.Details);

            Write("Main.cs", Code);

            Assert.Equal(EngineStatus.Open, (await engine.WaitAsync(_directory, EngineStatus.Question, Token)).Status);
            await WaitForLogAsync("csharp");
        }
        finally
        {
            await engine.CloseAsync(_directory, string.Empty, CancellationToken.None);
        }
    }

    [Fact]
    public async Task Open_NoGodot_SaysWhy()
    {
        var engine = new GodotEngine(_data, Path.Combine(_directory, "missing"), TimeProvider.System);

        var result = await engine.OpenAsync(_directory, string.Empty, Token);

        Assert.Equal(EngineStatus.Failed, result.Status);
        Assert.NotEmpty(result.Details);
    }

    [Fact]
    public void Instructions_CSharpProject_NameTheBuild()
    {
        Assert.True(_engine.Supports(_directory));
        Assert.DoesNotContain("C#", _engine.GetInstructions(_directory));

        Write("project.godot", Settings + "\nconfig/features=PackedStringArray(\"4.8\", \"C#\")\n");

        Assert.Contains("C#", _engine.GetInstructions(_directory));
        Assert.Contains(new Project(_directory, _data).EngineLogPath, _engine.GetInstructions(_directory));
    }
}
