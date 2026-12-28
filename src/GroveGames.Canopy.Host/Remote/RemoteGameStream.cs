using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Remote;

// The game of a tab on another computer.
internal sealed class RemoteGameStream : IGameStream
{
    private readonly RemoteWorkspaces _workspaces;
    private readonly ulong _tab;
    private readonly FrameBuffer _frames;
    private readonly AppleVideoDecoder _decoder;
    private readonly Lock _decoderLock;
    private byte[] _picture;
    private bool _isRestarting;
    private volatile bool _isRunning;
    private bool _isPaused;
    private int _width;
    private int _height;
    private double _scale;

    public bool IsRunning => _isRunning;
    public bool HasFrame => _frames.HasFrame;

    public event Action? RunningChanged;
    public event Action? FrameReady;

    public RemoteGameStream(RemoteWorkspaces workspaces, ulong tab)
    {
        ArgumentNullException.ThrowIfNull(workspaces);

        _workspaces = workspaces;
        _tab = tab;
        _frames = new FrameBuffer();
        _decoder = new AppleVideoDecoder();
        _decoderLock = new Lock();
        _picture = [];
        _isPaused = true;
    }

    public bool TryTakeFrame(ref byte[] buffer, out int length)
    {
        return _frames.TryTake(ref buffer, out length);
    }

    public void SetView(int width, int height, double scale)
    {
        if (width <= 0 || height <= 0 || (width == _width && height == _height && scale == _scale))
        {
            return;
        }

        _width = width;
        _height = height;
        _scale = scale;
        _workspaces.Send(RemoteInput.Resize(_tab, width, height, scale));
    }

    public void SetPaused(bool isPaused)
    {
        if (_isPaused == isPaused)
        {
            return;
        }

        _isPaused = isPaused;
        _workspaces.Send(RemoteInput.Simple(isPaused ? RemoteInputKind.Leave : RemoteInputKind.Watch, _tab));
    }

    public void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y)
    {
        _workspaces.Send(RemoteInput.Pointer(_tab, phase, button, x, y));
    }

    public void SendScroll(double x, double y)
    {
        _workspaces.Send(RemoteInput.Scroll(_tab, x, y));
    }

    public void SendKey(ushort usage, string text, bool isPressed)
    {
        _workspaces.Send(RemoteInput.Key(_tab, usage, text, isPressed));
    }

    public void ResetInput()
    {
        _workspaces.Send(RemoteInput.Simple(RemoteInputKind.Reset, _tab));
    }

    internal void Resume()
    {
        if (_width > 0)
        {
            _workspaces.Send(RemoteInput.Resize(_tab, _width, _height, _scale));
        }

        if (!_isPaused)
        {
            _workspaces.Send(RemoteInput.Simple(RemoteInputKind.Watch, _tab));
        }
    }

    internal void SetRunning(bool isRunning)
    {
        if (_isRunning != isRunning)
        {
            _isRunning = isRunning;
            RunningChanged?.Invoke();
        }
    }

    // Every frame has to be decoded, also one that nobody will see.
    internal void ReceiveVideo(ReadOnlySpan<byte> frame)
    {
        if (AppleVideoDecoder.IsStart(frame))
        {
            _isRestarting = false;
        }

        if (_isRestarting)
        {
            return;
        }

        if (TryDecode(frame))
        {
            FrameReady?.Invoke();
            return;
        }

        // The system takes the decoder away while an app is not on the screen.
        _isRestarting = true;
        _workspaces.Send(RemoteInput.Simple(RemoteInputKind.Restart, _tab));
    }

    // Gives back what decoding needs. A frame that comes later opens it again.
    internal void Release()
    {
        lock (_decoderLock)
        {
            _decoder.Dispose();
            _picture = [];
        }
    }

    internal void Receive(ReadOnlySpan<byte> frame)
    {
        _frames.Write(frame);
        FrameReady?.Invoke();
    }

    private bool TryDecode(ReadOnlySpan<byte> frame)
    {
        lock (_decoderLock)
        {
            if (!_decoder.TryDecode(frame, ref _picture, out var length))
            {
                return false;
            }

            _frames.Trade(ref _picture, length);
            return true;
        }
    }
}
