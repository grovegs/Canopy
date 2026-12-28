using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Games;

public sealed class SharedGameTests
{
    private class TestStream : IGameStream
    {
        private readonly List<string> _calls;
        private byte[]? _frame;

        public bool IsRunning => true;
        public bool HasFrame => _frame is not null;
        public List<string> Calls => _calls;

        public event Action? RunningChanged;
        public event Action? FrameReady;

        public TestStream()
        {
            _calls = [];
        }

        public void Show(byte[] frame)
        {
            _frame = frame;
            FrameReady?.Invoke();
        }

        public bool TryTakeFrame(ref byte[] buffer, out int length)
        {
            if (buffer.Length < _frame!.Length)
            {
                buffer = new byte[_frame.Length];
            }

            _frame.CopyTo(buffer, 0);
            length = _frame.Length;
            return true;
        }

        public void SetView(int width, int height, double scale)
        {
            _calls.Add($"view {width}x{height}");
        }

        public void SetPaused(bool isPaused)
        {
            _calls.Add(isPaused ? "pause" : "go on");
            RunningChanged?.Invoke();
        }

        public void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y)
        {
            _calls.Add(phase.ToString());
        }

        public void SendScroll(double x, double y)
        {
        }

        public void SendKey(ushort usage, string text, bool isPressed)
        {
            _calls.Add("key " + text);
        }

        public void ResetInput()
        {
            _calls.Add("reset");
        }
    }

    private sealed class TestPictureStream : TestStream, IPictureStream
    {
        public event Action<nint>? PictureReady;

        public void ShowPicture(nint picture)
        {
            PictureReady?.Invoke(picture);
        }

        public void SetWanted(bool jpegs, bool pictures)
        {
            Calls.Add($"wanted {jpegs} {pictures}");
        }
    }

    private static byte[]? Take(GameViewer viewer)
    {
        byte[] buffer = [];
        return viewer.TryTakeFrame(ref buffer, out var length) ? buffer[..length] : null;
    }

    [Fact]
    public void Frame_TwoViewers_BothGetItAndALateOneTheLast()
    {
        var stream = new TestStream();
        var game = new SharedGame(stream);
        using var first = game.Open();
        using var second = game.Open();
        first.SetPaused(false);

        stream.Show([1]);
        stream.Show([2, 2]);

        Assert.Equal([2, 2], Take(first));
        Assert.Null(Take(first));
        Assert.Null(Take(second));
        second.SetPaused(false);
        Assert.Equal([2, 2], Take(second));
    }

    [Fact]
    public void Paused_GameStopsSendingOnlyWhenNobodyWatches()
    {
        var stream = new TestStream();
        var game = new SharedGame(stream);
        var first = game.Open();
        var second = game.Open();
        first.SetPaused(false);
        second.SetPaused(false);
        stream.Calls.Clear();

        first.SetPaused(true);
        Assert.DoesNotContain("pause", stream.Calls);
        second.Dispose();

        Assert.Equal("pause", stream.Calls[^1]);
    }

    [Fact]
    public void Size_IsThatOfTheViewerWhoPlays()
    {
        var stream = new TestStream();
        var game = new SharedGame(stream);
        var notebook = game.Open();
        var phone = game.Open();
        phone.SetView(300, 700, 3);
        phone.SetPaused(false);
        notebook.SetView(800, 600, 2);
        notebook.SetPaused(false);
        Assert.Equal("view 800x600", stream.Calls[^1]);
        stream.Calls.Clear();

        phone.SendPointer(GamePointerPhase.Moved, GamePointerButton.Left, 0, 0);
        Assert.DoesNotContain("view 300x700", stream.Calls);
        phone.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Left, 0, 0);

        Assert.Equal(["reset", "view 300x700", "Pressed"], stream.Calls[^3..]);
        phone.Dispose();
        Assert.Equal("view 800x600", stream.Calls[^1]);
    }

    [Fact]
    public void Size_ChangesWhenAViewerOpensTheGame_NotAtItsFirstTouch()
    {
        var stream = new TestStream();
        var game = new SharedGame(stream);
        using var notebook = game.Open();
        using var phone = game.Open();
        notebook.SetView(800, 600, 2);
        notebook.SetPaused(false);
        phone.SetView(300, 700, 3);

        phone.SetPaused(false);
        Assert.Contains("view 300x700", stream.Calls);
        stream.Calls.Clear();
        phone.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Left, 0, 0);

        Assert.Equal(["Pressed"], stream.Calls);
    }

    [Fact]
    public void Open_WithoutFrames_PlaysAndGivesItsSizeButStartsNoFrames()
    {
        var stream = new TestStream();
        var game = new SharedGame(stream);
        using var window = game.Open(takesFrames: false);
        window.SetView(800, 600, 2);
        window.SetPaused(false);

        stream.Show([1]);
        window.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Left, 0, 0);

        Assert.Null(Take(window));
        Assert.Equal(["pause", "view 800x600", "Pressed"], stream.Calls);
    }

    [Fact]
    public void Frames_Many_DoNotAllocate()
    {
        var stream = new TestStream();
        var game = new SharedGame(stream);
        using var viewer = game.Open();
        viewer.SetPaused(false);
        var frame = new byte[100];
        byte[] buffer = [];

        for (var i = 0; i < 5; i++)
        {
            stream.Show(frame);
            viewer.TryTakeFrame(ref buffer, out _);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < 100; i++)
        {
            stream.Show(frame);
            viewer.TryTakeFrame(ref buffer, out _);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Picture_VideoAndJpegViewer_EachGetsItsOwnKind()
    {
        Assert.SkipUnless(AppleMedia.IsSupported, "Only macOS and iOS have pictures.");
        var stream = new TestPictureStream();
        var game = new SharedGame(stream);
        using var video = game.Open(takesPictures: true);
        using var jpeg = game.Open();
        video.SetPaused(false);
        Assert.Contains("wanted False True", stream.Calls);
        jpeg.SetPaused(false);
        Assert.Contains("wanted True True", stream.Calls);

        // Any object of the system can be counted like a picture.
        var picture = AppleMedia.CreateNumber(1);
        stream.ShowPicture(picture);
        stream.Show([1]);

        Assert.True(video.TryTakePicture(out var taken));
        Assert.Equal(picture, taken);
        Assert.False(video.TryTakePicture(out _));
        Assert.Null(Take(video));
        Assert.False(jpeg.TryTakePicture(out _));
        Assert.Equal([1], Take(jpeg));
        AppleMedia.CFRelease(taken);
        AppleMedia.CFRelease(picture);
    }

    [Fact]
    public void Picture_StreamWithoutThem_VideoViewerGetsJpegs()
    {
        var stream = new TestStream();
        var game = new SharedGame(stream);
        using var video = game.Open(takesPictures: true);
        video.SetPaused(false);

        stream.Show([1]);

        Assert.Equal([1], Take(video));
    }
}
