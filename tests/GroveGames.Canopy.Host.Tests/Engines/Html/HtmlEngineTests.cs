using System.Diagnostics;
using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Engines.Html;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Engines.Html;

public sealed class HtmlEngineTests : IAsyncLifetime
{
    private const string Page = """
        <body style="margin:0;background:#00f"><script src="game.js"></script>
        <script>
        console.log("size", innerWidth, innerHeight, devicePixelRatio, "saved", localStorage.getItem("level"));
        localStorage.setItem("level", "2");
        for (const type of ["pointerdown", "pointerup", "keydown", "keyup", "wheel"])
            addEventListener(type, e => console.log(type, e.code ?? "", e.key ?? "", e.clientX ?? "", e.clientY ?? "", e.button ?? ""));
        addEventListener("wheel", e => console.log("delta", e.deltaX, e.deltaY));
        fetch("missing.json");
        addEventListener("keydown", e => { if (e.key === "a") console.log("answer", confirm("Leave?")); if (e.key === "x") null.f(); });
        setInterval(() => document.body.style.background = "#" + Math.floor(Math.random() * 4095).toString(16).padStart(3, "0"), 16);
        </script>
        """;

    private static readonly BrowserProgram s_program = new(Path.Combine(Path.GetTempPath(), "canopy-test-browsers"), new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, TimeProvider.System);

    private readonly string _directory;
    private readonly string _data;
    private readonly HtmlEngine _engine;
    private readonly IGameStream _stream;
    private byte[] _frame;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public HtmlEngineTests()
    {
        var root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        _directory = Path.Combine(root, "Game");
        _data = Path.Combine(root, "data");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "index.html"), Page);
        File.WriteAllText(Path.Combine(_directory, "game.js"), "console.log('version 1')");
        _engine = new HtmlEngine(_data, TimeProvider.System, s_program);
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

    private async Task OpenAsync()
    {
        await s_program.AddAsync(BrowserRelease.FindForThisComputer()!.Value, Token);
        _stream.SetView(300, 200, 2);
        var result = await _engine.OpenAsync(_directory, string.Empty, Token);
        Assert.True(result.Status == EngineStatus.Open, $"{result.Details} {ReadLog()}");
        await WaitForLogAsync("version 1");
        await WaitForAsync(() => _stream.IsRunning);
    }

    private string ReadLog()
    {
        using var reader = new StreamReader(new FileStream(new Project(_directory, _data).EngineLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    private Task WaitForLogAsync(string text)
    {
        return WaitForAsync(() => ReadLog().Contains(text), ReadLog);
    }

    private Task WaitForFrameAsync(GameSize size)
    {
        var last = default(GameSize);
        return WaitForAsync(() => _stream.TryTakeFrame(ref _frame, out var length) && (last = ReadSize(_frame.AsSpan(0, length))) == size, () => $"Wanted {size}, got {last}.");
    }

    private Task WaitForGameAsync(GameSize size)
    {
        return WaitForAsync(() => _stream.TryTakeFrame(ref _frame, out var length) && ReadSize(_frame.AsSpan(0, length)) == size && _frame[Nv12Picture.HeaderSize + (size.Width * size.Height) - 1] > 100, () => $"The game is not in the picture of {size}.");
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
    public async Task Open_Page_SendsFramesUntilItIsPausedOrClosed()
    {
        await OpenAsync();
        var frames = 0;
        _stream.FrameReady += () => Interlocked.Increment(ref frames);

        await WaitForAsync(() => Volatile.Read(ref frames) > 20);
        Assert.True(_stream.TryTakeFrame(ref _frame, out var length));
        Assert.Equal(new GameSize(600, 400), ReadSize(_frame.AsSpan(0, length)));

        _stream.SetPaused(true);
        var paused = await WaitUntilStillAsync(() => Volatile.Read(ref frames));
        _stream.SetPaused(false);
        await WaitForAsync(() => Volatile.Read(ref frames) > paused);

        var waiting = _engine.WaitAsync(_directory, EngineStatus.Open, Token);
        await _engine.CloseAsync(_directory, string.Empty, Token);
        Assert.Equal(EngineStatus.Closed, (await waiting).Status);
        Assert.False(_stream.IsRunning);
    }

    [Fact]
    public async Task Input_OnThePage_ArrivesWhereItWasMeant()
    {
        await OpenAsync();
        await WaitForLogAsync("size 300 200 2");

        _stream.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Right, 0.5, 0.25);
        _stream.SendPointer(GamePointerPhase.Released, GamePointerButton.Right, 0.5, 0.25);
        _stream.SendKey(0x1A, "w", true);
        _stream.SendKey(0x50, string.Empty, true);
        _stream.ResetInput();
        await WaitForLogAsync("keyup ArrowLeft");
        _stream.SendKey(0x07, "d", true);
        await WaitForLogAsync("keydown KeyD d");
        _stream.SendKey(0x07, "d", false);
        await WaitForLogAsync("keyup KeyD");
        _stream.SendScroll(0, -1);

        await WaitForLogAsync("delta 0 50");
        var log = ReadLog();
        Assert.Contains("pointerdown   150 50 2", log);
        Assert.Contains("pointerup   150 50 2", log);
        Assert.Contains("keydown KeyW w", log);
        Assert.Contains("keydown ArrowLeft ArrowLeft", log);
        Assert.Contains("keyup KeyW", log);
        Assert.Contains("keyup ArrowLeft", log);
    }

    [Fact]
    public async Task Resize_LayerDrawnOnlyOnce_StaysInThePicture()
    {
        await File.WriteAllTextAsync(Path.Combine(_directory, "index.html"), """
            <body style="margin:0;background:#000;overflow:hidden"><script src="game.js"></script><canvas id="still" width="2000" height="2000" style="position:absolute"></canvas><canvas id="moving" width="9" height="9" style="position:absolute"></canvas>
            <script>
            const once = still.getContext("2d");
            once.fillStyle = "#fff";
            once.fillRect(0, 0, 2000, 2000);
            const context = moving.getContext("2d");
            setInterval(() => { context.fillStyle = "#" + Math.floor(Math.random() * 4095).toString(16).padStart(3, "0"); context.fillRect(0, 0, 9, 9); }, 16);
            </script>
            """, Token);
        await OpenAsync();
        await WaitForGameAsync(new GameSize(600, 400));

        foreach (var size in (GameSize[])[new GameSize(390, 844), new GameSize(433, 611), new GameSize(390, 844)])
        {
            _stream.SetView(size.Width, size.Height, 2);
            await WaitForGameAsync(new GameSize(size.Width * 2, size.Height * 2));
        }

        for (var turn = 0; turn < 4; turn++)
        {
            for (var step = 1; step <= 12; step++)
            {
                _stream.SetView(390 + (turn * 150) + (step * 14), 844 - (step * 9), 2);
                await Task.Delay(16, Token);
            }

            var last = new GameSize((390 + (turn * 150) + (12 * 14)) * 2, (844 - (12 * 9)) * 2);
            await WaitForGameAsync(last);
            await Task.Delay(300, Token);
            _ = _stream.TryTakeFrame(ref _frame, out _);
            await WaitForFrameAsync(last);
            Assert.True(_frame[Nv12Picture.HeaderSize + (last.Width * last.Height) - 1] > 100, "The game left the picture.");
        }
    }

    [Fact]
    public async Task SetView_LargerThanTheWindow_ShowsThePageSmaller()
    {
        await OpenAsync();
        _stream.SetView(2048, 1024, 2);

        await WaitForFrameAsync(new GameSize(2048, 1024));

        _stream.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Left, 0.5, 0.5);
        await WaitForLogAsync("pointerdown   1024 512 0");
    }

    [Fact]
    public async Task PointerLock_OfThePage_KeepsThePlaceAndTellsTheMovement()
    {
        await File.WriteAllTextAsync(Path.Combine(_directory, "index.html"), """
            <body style="margin:0;height:100vh;background:#e8a060"><script src="game.js"></script><canvas width="10" height="10"></canvas>
            <script>
            const canvas = document.querySelector("canvas");
            document.onpointerlockchange = () => console.log("lock", document.pointerLockElement === canvas);
            onmousedown = () => document.pointerLockElement ? document.exitPointerLock() : canvas.requestPointerLock();
            onmousemove = e => console.log("move", e.movementX, e.movementY, e.clientX, e.target.tagName);
            </script>
            """, Token);
        await OpenAsync();
        await WaitForGameAsync(new GameSize(600, 400));

        _stream.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Left, 0.5, 0.5);
        await WaitForLogAsync("lock true");
        _stream.SendPointer(GamePointerPhase.Moved, GamePointerButton.Left, 0.6, 0.55);
        await WaitForLogAsync("move 30 10 150 CANVAS");
        _stream.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Left, 0.6, 0.55);
        await WaitForLogAsync("lock false");
        _stream.SendPointer(GamePointerPhase.Moved, GamePointerButton.Left, 0.5, 0.55);
        await WaitForLogAsync("move -30 0 150 BODY");
    }

    [Fact]
    public async Task FullScreen_OfThePage_KeepsTheSize()
    {
        await File.WriteAllTextAsync(Path.Combine(_directory, "index.html"), """
            <body style="background:#e8a060"><script src="game.js"></script>
            <script>onmousedown = () => document.body.requestFullscreen().then(() => console.log("full", innerWidth, innerHeight), e => console.log("no", e));</script>
            """, Token);
        await OpenAsync();
        await WaitForGameAsync(new GameSize(600, 400));

        _stream.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Left, 0.5, 0.5);

        await WaitForLogAsync("full 300 200");
    }

    [Fact]
    public async Task ChangedFile_PageThatAsksBeforeItLeaves_Reloads()
    {
        await File.WriteAllTextAsync(Path.Combine(_directory, "index.html"), """
            <body style="background:#e8a060"><script src="game.js"></script>
            <script>onbeforeunload = e => { e.preventDefault(); e.returnValue = "stay"; }; onmousedown = () => console.log("pressed");</script>
            """, Token);
        await OpenAsync();
        await WaitForFrameAsync(new GameSize(600, 400));
        _stream.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Left, 0.5, 0.5);
        await WaitForLogAsync("pressed");

        await File.WriteAllTextAsync(Path.Combine(_directory, "game.js"), "console.log('version 2')", Token);

        await WaitForLogAsync("version 2");
    }

    [Fact]
    public async Task Resize_BeforeAndWhileThePageRuns_IsTheSizeOfThePage()
    {
        await _engine.ResizeAsync(_directory, new GameSize(390, 844), Token);
        await OpenAsync();
        await WaitForLogAsync("size 390 844 1");
        await WaitForFrameAsync(new GameSize(390, 844));
        _stream.SetView(1024, 1024, 2);

        await _engine.ResizeAsync(_directory, new GameSize(1024, 2048), Token);
        await WaitForFrameAsync(new GameSize(1024, 2048));
        _stream.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Left, 0.5, 0.5);
        await WaitForLogAsync("pointerdown   512 1024 0");

        await _engine.ResizeAsync(_directory, default, Token);
        await WaitForFrameAsync(new GameSize(2048, 2048));
        _stream.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Left, 0.5, 0.5);
        await WaitForLogAsync("pointerdown   512 512 0");
    }

    [Fact]
    public async Task ChangedFile_ReloadsAndKeepsWhatTheGameSaved()
    {
        await OpenAsync();
        await WaitForLogAsync("saved null");
        await WaitForLogAsync("not found: /missing.json");

        await File.WriteAllTextAsync(Path.Combine(_directory, "game.js"), "console.log('version 2')", Token);

        await WaitForLogAsync("version 2");
        await WaitForLogAsync("saved 2");
        Assert.DoesNotContain("version 1", ReadLog());
    }

    [Fact]
    public async Task Dialog_OfThePage_IsAQuestion()
    {
        await OpenAsync();
        _stream.SendKey(0x04, "a", true);

        var question = await _engine.WaitAsync(_directory, EngineStatus.Open, Token);
        Assert.Equal((EngineStatus.Question, "Leave?"), (question.Status, question.Details));
        Assert.Equal(["OK", "Cancel"], question.Choices.Select(choice => choice.Label));
        await _engine.AnswerAsync(_directory, question.Choices[1].Value, Token);

        Assert.Equal(EngineStatus.Open, (await _engine.WaitAsync(_directory, EngineStatus.Question, Token)).Status);
        await WaitForLogAsync("answer false");
    }

    [Theory]
    [InlineData(1, 300, 200)]
    [InlineData(1.5, 450, 300)]
    public async Task FirstFrame_AfterResize_HasTheColorsOfThePage(double scale, int width, int height)
    {
        await File.WriteAllTextAsync(Path.Combine(_directory, "index.html"), """
            <body style="margin:0;background:#e8a060"><script src="game.js"></script>
            <div style="position:absolute;left:150px;width:151px;height:201px;background:#141">.</div>
            <script>let on = 0; setInterval(() => document.querySelector("div").textContent = on++, 16);</script>
            """, Token);
        await OpenAsync();
        _stream.SetView(301, 201, scale);
        var size = new GameSize(width, height);
        await WaitForFrameAsync(size);

        var pixels = new byte[size.Width * size.Height * 4];
        unsafe
        {
            fixed (byte* target = pixels)
            {
                Assert.True(Nv12Picture.TryShow(_frame.AsSpan(0, Nv12Picture.GetLength(size.Height, size.Width)), (nint)target, size.Width * 4));
            }
        }

        AssertColor([0x60, 0xA0, 0xE8], 0.25);
        AssertColor([0x11, 0x44, 0x11], 0.75);

        void AssertColor(byte[] color, double x)
        {
            var place = (size.Height / 2 * size.Width + (int)(size.Width * x)) * 4;

            for (var i = 0; i < 3; i++)
            {
                Assert.InRange(pixels[place + i], color[i] - 5, color[i] + 5);
            }
        }
    }

    [Fact]
    public async Task Resize_PageThatNeverMoves_StillSendsItsPicture()
    {
        await File.WriteAllTextAsync(Path.Combine(_directory, "index.html"), "<body style=\"background:#e8a060\"><script src=\"game.js\"></script>still", Token);
        await OpenAsync();

        foreach (var size in (GameSize[])[new GameSize(400, 300), new GameSize(200, 400), new GameSize(600, 200)])
        {
            await Task.Delay(100, Token);
            _stream.SetView(size.Width, size.Height, 1);
            await WaitForFrameAsync(size);
        }
    }

    [Fact]
    public async Task Exception_InThePage_IsInTheLog()
    {
        await OpenAsync();

        _stream.SendKey(0x1B, "x", true);

        await WaitForLogAsync("exception: TypeError");
    }

    [Fact]
    public async Task Run_RestartAndErrors_StartTheGameAgainAndTellWhatIsWrong()
    {
        await OpenAsync();
        Assert.Equal("The game has no errors.", await _engine.RunAsync(_directory, "errors", Token));
        await WaitForLogAsync("saved null");

        Assert.Equal("The game starts again.", await _engine.RunAsync(_directory, "restart", Token));
        await WaitForLogAsync("saved 2");
    }

    [Fact]
    public async Task Open_AfterClosing_KeepsWhatTheGameSaved()
    {
        await OpenAsync();
        await WaitForLogAsync("saved null");
        await _engine.CloseAsync(_directory, string.Empty, Token);

        await OpenAsync();

        await WaitForLogAsync("saved 2");
    }

    [Fact]
    public void Instructions_PageInAUnityProject_NameThePageAndUnity()
    {
        var page = Path.Combine(_directory, "Assets", "StreamingAssets", "Game", "index.html");
        Directory.CreateDirectory(Path.GetDirectoryName(page)!);
        File.Move(Path.Combine(_directory, "index.html"), page);

        var instructions = _engine.GetInstructions(_directory);

        Assert.True(_engine.Supports(_directory));
        Assert.Contains(page, instructions);
        Assert.Contains("wrapped in a Unity project", instructions);
    }

    [Fact]
    public async Task Open_GameThatAnotherBrowserSaved_BringsWhatItSaved()
    {
        await OpenAsync();
        await WaitForLogAsync("saved null");
        await _engine.CloseAsync(_directory, string.Empty, Token);
        var project = new Project(_directory, _data);
        Directory.CreateDirectory(Path.GetDirectoryName(project.OldPagePath)!);
        Directory.Move(project.PagePath, project.OldPagePath);

        await OpenAsync();

        await WaitForLogAsync("saved 2");
        Assert.True(Directory.Exists(Path.Combine(project.OldPagePath, "Local Storage")));
    }

    [Fact]
    public async Task Open_WithoutABrowser_AsksToAddIt()
    {
        var engine = new HtmlEngine(_data, TimeProvider.System);

        var result = await engine.OpenAsync(_directory, string.Empty, Token);

        Assert.Equal(EngineStatus.Question, result.Status);
        Assert.Equal(["Add the browser"], result.Choices.Select(static choice => choice.Label));
        Assert.False(Directory.Exists(Path.Combine(_data, "browsers")));
    }

    [Fact]
    public async Task Open_WithAnOlderBrowser_AsksToUpdateItOrUsesIt()
    {
        var added = await s_program.AddAsync(BrowserRelease.FindForThisComputer()!.Value, Token);
        var folder = Path.Combine(Path.GetTempPath(), "canopy-test-browsers", BrowserRelease.Version);
        var older = Path.Combine(_data, "browsers", "1.0.0");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(older, Path.GetRelativePath(folder, added)))!);
        await File.WriteAllTextAsync(Path.Combine(older, Path.GetRelativePath(folder, added)), "nothing", Token);
        var engine = new HtmlEngine(_data, TimeProvider.System);

        var result = await engine.OpenAsync(_directory, string.Empty, Token);

        Assert.Equal(["Update the browser", "Not now"], result.Choices.Select(static choice => choice.Label));
        var kept = await engine.OpenAsync(_directory, result.Choices[1].Value, Token);
        Assert.Equal(EngineStatus.Failed, kept.Status);
    }
}
