using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Engines.Html;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Tests.Engines.Html;

[SupportedOSPlatform("macos")]
public sealed partial class HtmlSurfacesTests : IAsyncLifetime
{
    private const string Surface = "/System/Library/Frameworks/IOSurface.framework/IOSurface";
    private const int ReadOnly = 1;
    private const string Page = """
        <body style="margin:0;background:#e8a060;overflow:hidden">
        <canvas id="still" width="2000" height="50" style="position:absolute;left:0;top:0"></canvas>
        <canvas id="moving" width="9" height="9" style="position:absolute"></canvas>
        <script>
        const once = still.getContext("2d");
        once.fillStyle = "#114411";
        once.fillRect(0, 0, 2000, 50);
        const context = moving.getContext("2d");
        setInterval(() => { context.fillStyle = "#" + Math.floor(Math.random() * 4095).toString(16).padStart(3, "0"); context.fillRect(0, 0, 9, 9); }, 16);
        onpointerdown = e => console.log("pressed", e.clientX, e.clientY);
        onkeydown = e => console.log("typed", e.key);
        </script>
        """;

    private static readonly BrowserProgram s_program = new(Path.Combine(Path.GetTempPath(), "canopy-test-browsers"), new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, TimeProvider.System);

    private readonly string _root;
    private readonly string _directory;
    private readonly Project _project;
    private readonly HtmlEngine _engine;
    private readonly GameLink _link;
    private readonly LinkGameStream _stream;
    private readonly Lock _lock;
    private GameSurfaces? _surfaces;
    private GameSize _size;
    private uint _top;
    private uint _bottom;
    private int _frames;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public HtmlSurfacesTests()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The surfaces are for macOS.");

        _root = Directory.CreateTempSubdirectory("c-").FullName;
        _directory = Path.Combine(_root, "Game");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "index.html"), Page);
        _project = new Project(_directory, _root);
        _engine = new HtmlEngine(_root, TimeProvider.System, s_program);
        _link = new GameLink(_project.SocketPath, new MacSurfacePort(_project.SurfaceService));
        var page = (ILinkedStream)_engine.GetStream(_directory)!;
        page.Link();
        _stream = new LinkGameStream(_link, page);
        _lock = new Lock();
        _link.SurfacesReceived += OnSurfaces;
        _link.FrameReady += OnFrame;
        _link.Start();
        _link.SetWatched(true);
    }

    public ValueTask InitializeAsync()
    {
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _engine.CloseAsync(_directory, string.Empty, CancellationToken.None);
        _link.Dispose();
        _stream.Dispose();
        ReplaceSurfaces(null);
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task Resize_LinkedPage_SharesEverySizeWithItsColors()
    {
        await OpenAsync();
        await WaitForGameAsync(new GameSize(600, 400));

        foreach (var size in (GameSize[])[new GameSize(390, 844), new GameSize(433, 611), new GameSize(390, 844), new GameSize(300, 200)])
        {
            _stream.SetView(size.Width, size.Height, 2);
            await WaitForGameAsync(new GameSize(size.Width * 2, size.Height * 2));
            await Task.Delay(100, Token);
            await WaitForGameAsync(new GameSize(size.Width * 2, size.Height * 2));
        }

        for (var step = 1; step <= 40; step++)
        {
            _stream.SetView(300 + (step * 30), 200 + (step * 25), 2);
            await Task.Delay(16, Token);
        }

        await WaitForGameAsync(new GameSize(2048, 1638));
        await Task.Delay(300, Token);
        await WaitForGameAsync(new GameSize(2048, 1638));
    }

    [Fact]
    public async Task Input_OnLinkedPage_ReachesTheGame()
    {
        await OpenAsync();
        await WaitForGameAsync(new GameSize(600, 400));

        _stream.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Left, 0.5, 0.25);
        _stream.SendPointer(GamePointerPhase.Released, GamePointerButton.Left, 0.5, 0.25);
        _stream.SendKey(0x1A, "w", true);

        await WaitForAsync(() => ReadLog().Contains("pressed 150 50") && ReadLog().Contains("typed w"), ReadLog);
    }

    [Fact]
    public async Task Frames_WhenNobodyWatches_StopAndComeBack()
    {
        await OpenAsync();
        await WaitForAsync(() => Volatile.Read(ref _frames) > 60);

        _link.SetWatched(false);
        var stopped = await WaitUntilStillAsync(() => Volatile.Read(ref _frames));

        _link.SetWatched(true);
        await WaitForAsync(() => Volatile.Read(ref _frames) > stopped + 30);
    }

    [Fact]
    public async Task Pictures_OfLinkedPage_AreReadyForOtherDevices()
    {
        var pictures = 0;
        _stream.PictureReady += _ => Interlocked.Increment(ref pictures);
        _stream.SetPaused(false);

        await OpenAsync();

        await WaitForAsync(() => Volatile.Read(ref pictures) > 30);
        Assert.True(_stream.IsRunning);
    }

    private async Task OpenAsync()
    {
        await s_program.AddAsync(BrowserRelease.FindForThisComputer()!.Value, Token);
        _stream.SetView(300, 200, 2);
        var result = await _engine.OpenAsync(_directory, string.Empty, Token);
        Assert.True(result.Status == EngineStatus.Open, result.Details);
    }

    private Task WaitForGameAsync(GameSize size)
    {
        return WaitForAsync(() =>
        {
            lock (_lock)
            {
                return _size == size && IsClose(_top, 0x114411) && IsClose(_bottom, 0xE8A060);
            }
        }, () => $"Wanted {size}, got {_size} with {_top:X} and {_bottom:X} after {_frames} frames.");
    }

    private string ReadLog()
    {
        using var reader = new StreamReader(new FileStream(_project.EngineLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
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

    private static bool IsClose(uint color, uint wanted)
    {
        for (var shift = 0; shift < 24; shift += 8)
        {
            if (Math.Abs((int)(color >> shift & 0xFF) - (int)(wanted >> shift & 0xFF)) > 3)
            {
                return false;
            }
        }

        return true;
    }

    private void OnSurfaces(GameSurfaces surfaces)
    {
        _link.RetainSurfaces(surfaces);
        ReplaceSurfaces(surfaces);
    }

    private void ReplaceSurfaces(GameSurfaces? surfaces)
    {
        lock (_lock)
        {
            if (_surfaces is { } old)
            {
                _link.ReleaseSurfaces(old);
            }

            _surfaces = surfaces;
        }
    }

    private unsafe void OnFrame(int slot)
    {
        lock (_lock)
        {
            var surface = _surfaces!.Value.Handles[slot];
            _ = IOSurfaceLock(surface, ReadOnly, 0);
            var start = (byte*)IOSurfaceGetBaseAddress(surface);
            var row = (int)IOSurfaceGetBytesPerRow(surface);
            _size = new GameSize(_surfaces.Value.Width, _surfaces.Value.Height);
            _top = *(uint*)(start + (40 * row) + ((_size.Width - 10) * 4)) & 0xFFFFFF;
            _bottom = *(uint*)(start + ((_size.Height - 10) * row) + ((_size.Width - 10) * 4)) & 0xFFFFFF;
            _ = IOSurfaceUnlock(surface, ReadOnly, 0);
        }

        Interlocked.Increment(ref _frames);
    }

    [LibraryImport(Surface)]
    private static partial int IOSurfaceLock(nint surface, uint options, nint seed);

    [LibraryImport(Surface)]
    private static partial int IOSurfaceUnlock(nint surface, uint options, nint seed);

    [LibraryImport(Surface)]
    private static partial nint IOSurfaceGetBaseAddress(nint surface);

    [LibraryImport(Surface)]
    private static partial nuint IOSurfaceGetBytesPerRow(nint surface);
}
