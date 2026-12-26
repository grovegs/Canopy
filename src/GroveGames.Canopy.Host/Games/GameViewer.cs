namespace GroveGames.Canopy.Host.Games;

// One device that watches a game. Paused until it says otherwise.
public sealed class GameViewer : IGameStream, IDisposable
{
    private readonly SharedGame _game;
    private readonly FrameBuffer _frames;
    private readonly bool _takesFrames;
    private bool _isPaused;
    private int _width;
    private int _height;
    private double _scale;

    public bool IsRunning => _game.IsRunning;
    public bool HasFrame => _frames.HasFrame;
    internal bool IsPaused => _isPaused;
    internal bool TakesFrames => _takesFrames && !_isPaused;
    internal int Width => _width;
    internal int Height => _height;
    internal double Scale => _scale;

    public event Action? RunningChanged;
    public event Action? FrameReady;

    internal GameViewer(SharedGame game, bool takesFrames)
    {
        ArgumentNullException.ThrowIfNull(game);

        _game = game;
        _frames = new FrameBuffer();
        _takesFrames = takesFrames;
        _isPaused = true;
    }

    public bool TryTakeFrame(ref byte[] buffer, out int length)
    {
        return _frames.TryTake(ref buffer, out length);
    }

    public void SetView(int width, int height, double scale)
    {
        _game.SetView(this, width, height, scale);
    }

    public void SetPaused(bool isPaused)
    {
        _game.SetPaused(this, isPaused);
    }

    public void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y)
    {
        _game.SendPointer(this, phase, button, x, y);
    }

    public void SendScroll(double x, double y)
    {
        _game.SendScroll(x, y);
    }

    public void SendKey(ushort usage, string text, bool isPressed)
    {
        ArgumentNullException.ThrowIfNull(text);

        _game.SendKey(this, usage, text, isPressed);
    }

    public void ResetInput()
    {
        _game.ResetInput(this);
    }

    public void Dispose()
    {
        _game.Close(this);
    }

    internal void Resize(int width, int height, double scale)
    {
        _width = width;
        _height = height;
        _scale = scale;
    }

    internal void Pause(bool isPaused)
    {
        _isPaused = isPaused;
    }

    internal void Receive(ReadOnlySpan<byte> frame)
    {
        _frames.Write(frame);
        FrameReady?.Invoke();
    }

    internal void ShowRunning()
    {
        if (!_game.IsRunning)
        {
            _frames.Clear();
        }

        RunningChanged?.Invoke();
    }
}
