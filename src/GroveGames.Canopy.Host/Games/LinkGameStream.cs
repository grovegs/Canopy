using System.Runtime.Versioning;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Games;

[SupportedOSPlatform("macos")]
internal sealed class LinkGameStream : IPictureStream, IViewStream, IDisposable, IThreadPoolWorkItem
{
    private const int NoSlot = -1;

    private readonly GameLink _link;
    private readonly IGameStream? _player;
    private readonly Lock _surfacesLock;
    private GameSurfaces? _surfaces;
    private ApplePictureConverter? _converter;
    private volatile bool _isRunning;
    private volatile bool _isPaused;
    private int _slot;
    private int _isConverting;

    public bool IsRunning => _isRunning;
    public bool HasFrame => false;

    public event Action? RunningChanged;

    public event Action? FrameReady
    {
        add { }
        remove { }
    }

    public event Action<nint>? PictureReady;

    public event Action<GameSize>? ViewChanged;

    public LinkGameStream(GameLink link, IGameStream? player = null)
    {
        ArgumentNullException.ThrowIfNull(link);

        _link = link;
        _player = player;
        _surfacesLock = new Lock();
        _slot = NoSlot;
        _isPaused = true;
        link.SurfacesReceived += OnSurfacesReceived;
        link.FrameReady += OnFrameReady;
        link.Disconnected += OnDisconnected;
    }

    public bool TryTakeFrame(ref byte[] buffer, out int length)
    {
        length = 0;
        return false;
    }

    public void SetView(int width, int height, double scale)
    {
        if (_player is not null)
        {
            _player.SetView(width, height, scale);
            return;
        }

        ViewChanged?.Invoke(new GameSize((int)Math.Round(width * scale), (int)Math.Round(height * scale)));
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
        if (_player is not null)
        {
            _player.SendPointer(phase, button, x, y);
            return;
        }

        _link.SendPointer(phase, button, x, y);
    }

    public void SendScroll(double x, double y)
    {
        if (_player is not null)
        {
            _player.SendScroll(x, y);
            return;
        }

        _link.SendScroll(x, y);
    }

    public void SendKey(ushort usage, string text, bool isPressed)
    {
        if (_player is not null)
        {
            _player.SendKey(usage, text, isPressed);
            return;
        }

        _link.SendKey(usage, isPressed);
    }

    public void ResetInput()
    {
        if (_player is not null)
        {
            _player.ResetInput();
            return;
        }

        _link.ResetInput();
    }

    public void Dispose()
    {
        ReplaceSurfaces(null);
    }

    void IThreadPoolWorkItem.Execute()
    {
        var slot = Interlocked.Exchange(ref _slot, NoSlot);

        if (slot != NoSlot)
        {
            var picture = Convert(slot);
            _link.Release(slot);

            if (picture != 0)
            {
                PictureReady?.Invoke(picture);
                AppleMedia.CFRelease(picture);
            }
        }

        Volatile.Write(ref _isConverting, 0);

        if (Volatile.Read(ref _slot) != NoSlot)
        {
            Schedule();
        }
    }

    private void Schedule()
    {
        if (Interlocked.Exchange(ref _isConverting, 1) == 0)
        {
            ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
        }
    }

    private nint Convert(int slot)
    {
        lock (_surfacesLock)
        {
            if (_surfaces is not { } surfaces || slot >= surfaces.Handles.Length)
            {
                return 0;
            }

            _converter ??= new ApplePictureConverter(surfaces.Width, surfaces.Height);
            return _converter.Convert(surfaces.Handles[slot]);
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

            _converter?.Dispose();
            _converter = null;
            _surfaces = surfaces;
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

        Schedule();
    }
}
