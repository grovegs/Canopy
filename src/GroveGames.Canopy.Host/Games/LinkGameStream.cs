using System.Runtime.Versioning;

namespace GroveGames.Canopy.Host.Games;

// The game of a link as JPEGs, for devices that cannot reach the GPU texture. Encodes only while somebody watches.
[SupportedOSPlatform("macos")]
internal sealed class LinkGameStream : IGameStream, IDisposable, IThreadPoolWorkItem
{
    private const int NoSlot = -1;

    private readonly GameLink _link;
    private readonly FrameBuffer _frames;
    private readonly Lock _surfacesLock;
    private GameSurfaces? _surfaces;
    private MacFrameEncoder? _encoder;
    private volatile bool _isRunning;
    private volatile bool _isPaused;
    private int _slot;
    private int _isEncoding;

    public bool IsRunning => _isRunning;
    // Empty while no game runs.
    public GameSize Size
    {
        get
        {
            lock (_surfacesLock)
            {
                return _surfaces is { } surfaces ? new GameSize(surfaces.Width, surfaces.Height) : default;
            }
        }
    }

    public bool HasFrame => _frames.HasFrame;

    public event Action? RunningChanged;
    public event Action? FrameReady;

    public LinkGameStream(GameLink link)
    {
        ArgumentNullException.ThrowIfNull(link);

        _link = link;
        _frames = new FrameBuffer();
        _surfacesLock = new Lock();
        _slot = NoSlot;
        _isPaused = true;
        link.SurfacesReceived += OnSurfacesReceived;
        link.FrameReady += OnFrameReady;
        link.Disconnected += OnDisconnected;
    }

    public bool TryTakeFrame(ref byte[] buffer, out int length)
    {
        return _frames.TryTake(ref buffer, out length);
    }

    // The game decides its own size.
    public void SetView(int width, int height, double scale)
    {
    }

    public void SetPaused(bool isPaused)
    {
        if (_isPaused == isPaused)
        {
            return;
        }

        _isPaused = isPaused;
        _link.SetWatched(!isPaused);
    }

    public void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y)
    {
        _link.SendPointer(phase, button, x, y);
    }

    public void SendScroll(double x, double y)
    {
        _link.SendScroll(x, y);
    }

    public void SendKey(ushort usage, string text, bool isPressed)
    {
        _link.SendKey(usage, isPressed);
    }

    public void ResetInput()
    {
        _link.ResetInput();
    }

    // Comes after the link is disposed, which sends no more events.
    public void Dispose()
    {
        ReplaceSurfaces(null);
    }

    // Off the link's thread, which has the window waiting for the same frame.
    void IThreadPoolWorkItem.Execute()
    {
        var slot = Interlocked.Exchange(ref _slot, NoSlot);

        if (slot != NoSlot)
        {
            if (TryEncode(slot))
            {
                FrameReady?.Invoke();
            }

            _link.Release(slot);
        }

        Volatile.Write(ref _isEncoding, 0);

        if (Volatile.Read(ref _slot) != NoSlot)
        {
            Encode();
        }
    }

    private void Encode()
    {
        if (Interlocked.Exchange(ref _isEncoding, 1) == 0)
        {
            ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
        }
    }

    private bool TryEncode(int slot)
    {
        lock (_surfacesLock)
        {
            if (_surfaces is not { } surfaces || slot >= surfaces.Handles.Length)
            {
                return false;
            }

            _encoder ??= new MacFrameEncoder(surfaces.Width, surfaces.Height);

            if (!_encoder.TryEncode(surfaces.Handles[slot], out var frame))
            {
                return false;
            }

            _frames.Write(frame);
            return true;
        }
    }

    private void ReplaceSurfaces(GameSurfaces? surfaces)
    {
        Interlocked.Exchange(ref _slot, NoSlot);

        lock (_surfacesLock)
        {
            if (_surfaces is { } old)
            {
                _link.ReleaseSurfaces(old);
            }

            _encoder?.Dispose();
            _encoder = null;
            _surfaces = surfaces;
            _frames.Clear();
        }

        _isRunning = surfaces is not null;
        RunningChanged?.Invoke();
    }

    private void OnSurfacesReceived(GameSurfaces surfaces)
    {
        _link.RetainSurfaces(surfaces);
        ReplaceSurfaces(surfaces);
    }

    private void OnDisconnected()
    {
        ReplaceSurfaces(null);
    }

    private void OnFrameReady(int slot)
    {
        if (_isPaused)
        {
            return;
        }

        _link.Retain(slot);
        var stale = Interlocked.Exchange(ref _slot, slot);

        if (stale != NoSlot)
        {
            _link.Release(stale);
        }

        Encode();
    }
}
