using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Games;

// Lets several devices watch and play one game. The game has the size of the device that opened or used it last.
internal sealed class SharedGame
{
    private readonly IGameStream _stream;
    private readonly IPictureStream? _pictures;
    private readonly Lock _lock;
    private readonly List<GameViewer> _viewers;
    private GameViewer? _player;
    private byte[] _frame;
    private int _length;
    private nint _picture;
    private bool _isPaused;

    public bool IsRunning => _stream.IsRunning;

    // Comes from any thread.
    public event Action? RunningChanged;

    public SharedGame(IGameStream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        _stream = stream;
        _pictures = stream as IPictureStream;
        _lock = new Lock();
        _viewers = [];
        _frame = [];
        _isPaused = true;
        stream.SetPaused(true);
        stream.RunningChanged += OnRunningChanged;
        stream.FrameReady += OnFrameReady;

        if (_pictures is not null)
        {
            _pictures.PictureReady += OnPictureReady;
        }
    }

    // Whoever sees the game in another way only plays it, and takes no frames.
    // Whoever turns them into video takes pictures, when the game has them.
    public GameViewer Open(bool takesFrames = true, bool takesPictures = false)
    {
        var viewer = new GameViewer(this, takesFrames, takesPictures && _pictures is not null);

        lock (_lock)
        {
            _viewers.Add(viewer);
        }

        return viewer;
    }

    internal void Close(GameViewer viewer)
    {
        lock (_lock)
        {
            _viewers.Remove(viewer);
            Leave(viewer);
        }
    }

    internal void SetPaused(GameViewer viewer, bool isPaused)
    {
        lock (_lock)
        {
            if (viewer.IsPaused == isPaused || !_viewers.Contains(viewer))
            {
                return;
            }

            viewer.Pause(isPaused);

            if (isPaused)
            {
                Leave(viewer);
                return;
            }

            // Not only at the first touch, which would change the size under the finger.
            Play(viewer);

            // A game that stands still sends no new frame, so a second viewer starts with the last one.
            if (_picture != 0 && viewer.TakesFrames && viewer.TakesPictures)
            {
                viewer.ReceivePicture(_picture);
            }
            else if (_length > 0 && viewer.TakesFrames && !viewer.TakesPictures)
            {
                viewer.Receive(_frame.AsSpan(0, _length));
            }

            UpdatePaused();
        }
    }

    internal void SetView(GameViewer viewer, int width, int height, double scale)
    {
        lock (_lock)
        {
            viewer.Resize(width, height, scale);

            if (_player == viewer)
            {
                Play(viewer);
            }
        }
    }

    internal void SendPointer(GameViewer viewer, GamePointerPhase phase, GamePointerButton button, double x, double y)
    {
        lock (_lock)
        {
            if (phase == GamePointerPhase.Pressed && _player != viewer)
            {
                Play(viewer);
            }

            _stream.SendPointer(phase, button, x, y);
        }
    }

    internal void SendScroll(double x, double y)
    {
        lock (_lock)
        {
            _stream.SendScroll(x, y);
        }
    }

    internal void SendKey(GameViewer viewer, ushort usage, string text, bool isPressed)
    {
        lock (_lock)
        {
            if (isPressed && _player != viewer)
            {
                Play(viewer);
            }

            _stream.SendKey(usage, text, isPressed);
        }
    }

    // Only the keys of the one who plays are pressed.
    internal void ResetInput(GameViewer viewer)
    {
        lock (_lock)
        {
            if (_player == viewer)
            {
                _stream.ResetInput();
            }
        }
    }

    private void Play(GameViewer viewer)
    {
        if (_player is not null && _player != viewer)
        {
            _stream.ResetInput();
        }

        _player = viewer;

        if (viewer.Width > 0 && viewer.Height > 0)
        {
            _stream.SetView(viewer.Width, viewer.Height, viewer.Scale);
        }
    }

    private void Leave(GameViewer viewer)
    {
        if (_player == viewer)
        {
            _stream.ResetInput();
            _player = null;

            if (_viewers.Find(static candidate => !candidate.IsPaused) is { } next)
            {
                Play(next);
            }
        }

        UpdatePaused();
    }

    private void UpdatePaused()
    {
        _pictures?.SetWanted(_viewers.Exists(static viewer => viewer.TakesFrames && !viewer.TakesPictures), _viewers.Exists(static viewer => viewer.TakesFrames && viewer.TakesPictures));
        var isPaused = _viewers.TrueForAll(static viewer => !viewer.TakesFrames);

        if (_isPaused != isPaused)
        {
            _isPaused = isPaused;
            _stream.SetPaused(isPaused);
        }
    }

    private void OnRunningChanged()
    {
        lock (_lock)
        {
            if (!_stream.IsRunning)
            {
                _length = 0;
                KeepPicture(0);
            }

            foreach (var viewer in _viewers)
            {
                viewer.ShowRunning();
            }
        }

        RunningChanged?.Invoke();
    }

    private void KeepPicture(nint picture)
    {
        if (picture != 0)
        {
            AppleMedia.CFRetain(picture);
        }

        if (_picture != 0)
        {
            AppleMedia.CFRelease(_picture);
        }

        _picture = picture;
    }

    private void OnPictureReady(nint picture)
    {
        lock (_lock)
        {
            KeepPicture(picture);

            foreach (var viewer in _viewers)
            {
                if (viewer.TakesFrames && viewer.TakesPictures)
                {
                    viewer.ReceivePicture(picture);
                }
            }
        }
    }

    private void OnFrameReady()
    {
        lock (_lock)
        {
            if (!_stream.TryTakeFrame(ref _frame, out var length))
            {
                return;
            }

            _length = length;

            foreach (var viewer in _viewers)
            {
                if (viewer.TakesFrames && !viewer.TakesPictures)
                {
                    viewer.Receive(_frame.AsSpan(0, length));
                }
            }
        }
    }
}
