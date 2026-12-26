using System.Collections.Immutable;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Desktop.Games;

[SupportedOSPlatform("macos")]
internal sealed class GameView : Control
{
    private const int NoSlot = -1;
    private static readonly TimeSpan s_releasePoll = TimeSpan.FromMilliseconds(1);

    private readonly GameLink _link;
    private readonly HashSet<ushort> _pressedKeys;
    private readonly Action _show;
    private readonly Lock _heldLock;
    private readonly List<int> _held;
    private bool _isPaused;
    private MetalSharedEvent? _acquired;
    private MetalSharedEvent? _released;
    private ICompositionGpuInterop? _interop;
    private CompositionDrawingSurface? _surface;
    private CompositionSurfaceVisual? _visual;
    private ICompositionImportedGpuSemaphore? _wait;
    private ICompositionImportedGpuSemaphore? _signal;
    private ImmutableArray<ICompositionImportedGpuImage> _images;
    private GameSurfaces? _surfaces;
    private Rect _picture;
    private ulong _signalValue;
    private int _pendingSlot;
    private long _shownFrames;

    public Rect Picture => _picture;
    public long ShownFrames => _shownFrames;
    public bool IsRunning => _surfaces is not null;

    public event Action? RunningChanged;

    public GameView(GameLink link)
    {
        ArgumentNullException.ThrowIfNull(link);

        _link = link;
        _pressedKeys = [];
        _show = Show;
        _heldLock = new Lock();
        _held = new List<int>(GameLink.SlotCount);
        _images = [];
        _pendingSlot = NoSlot;
        ClipToBounds = true;
        Focusable = true;
        link.SurfacesReceived += OnSurfacesReceived;
        link.FrameReady += OnFrameReady;
        link.Disconnected += OnDisconnected;
    }

    // A game that gets no surface back has none to draw into, so it stops copying frames nobody sees.
    public void SetPaused(bool isPaused)
    {
        lock (_heldLock)
        {
            _isPaused = isPaused;

            if (isPaused)
            {
                return;
            }

            foreach (var slot in _held)
            {
                _link.Release(slot);
            }

            _held.Clear();
        }
    }

    public override void Render(DrawingContext context)
    {
        // Without a fill the control takes no pointer input.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
    }

    internal static Rect Fit(Size bounds, int width, int height)
    {
        var scale = Math.Min(bounds.Width / width, bounds.Height / height);
        var size = new Size(width * scale, height * scale);
        return new Rect(new Point((bounds.Width - size.Width) / 2, (bounds.Height - size.Height) / 2), size);
    }

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        var compositor = ElementComposition.GetElementVisual(this)!.Compositor;
        var interop = await compositor.TryGetCompositionGpuInterop();

        if (interop is null || !interop.SupportedImageHandleTypes.Contains(KnownPlatformGraphicsExternalImageHandleTypes.IOSurfaceRef))
        {
            return;
        }

        _interop = interop;
        _acquired = new MetalSharedEvent();
        _released = new MetalSharedEvent();
        _wait = interop.ImportSemaphore(new PlatformHandle(_acquired.Handle, KnownPlatformGraphicsExternalSemaphoreHandleTypes.MetalSharedEvent));
        _signal = interop.ImportSemaphore(new PlatformHandle(_released.Handle, KnownPlatformGraphicsExternalSemaphoreHandleTypes.MetalSharedEvent));
        _surface = compositor.CreateDrawingSurface();
        _visual = compositor.CreateSurfaceVisual();
        _visual.Surface = _surface;
        ElementComposition.SetElementChildVisual(this, _visual);
        Import();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Place(finalSize);
        return finalSize;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        Focus();
        SendPointer(GamePointerPhase.Pressed, e, e.GetCurrentPoint(this).Properties.PointerUpdateKind.GetMouseButton());
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        SendPointer(GamePointerPhase.Moved, e, MouseButton.Left);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        SendPointer(GamePointerPhase.Released, e, e.InitialPressMouseButton);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        _link.SendScroll(e.Delta.X, e.Delta.Y);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var usage = KeyUsage.Get(e.PhysicalKey);

        // Cmd belongs to the app and the system, not to the game.
        if (!IsRunning || usage == 0 || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            return;
        }

        e.Handled = true;

        if (_pressedKeys.Add(usage))
        {
            _link.SendKey(usage, true);
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        var usage = KeyUsage.Get(e.PhysicalKey);

        if (_pressedKeys.Remove(usage))
        {
            _link.SendKey(usage, false);
            e.Handled = true;
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _pressedKeys.Clear();
        _link.ResetInput();
    }

    private void SendPointer(GamePointerPhase phase, PointerEventArgs e, MouseButton button)
    {
        if (!IsRunning || _picture.Width <= 0)
        {
            return;
        }

        var point = e.GetPosition(this);
        var gameButton = button switch
        {
            MouseButton.Right => GamePointerButton.Right,
            MouseButton.Middle => GamePointerButton.Middle,
            _ => GamePointerButton.Left,
        };
        _link.SendPointer(phase, gameButton, (point.X - _picture.X) / _picture.Width, (point.Y - _picture.Y) / _picture.Height);
    }

    private void Place(Size bounds)
    {
        if (_surfaces is not { } surfaces)
        {
            return;
        }

        _picture = Fit(bounds, surfaces.Width, surfaces.Height);

        if (_visual is not null)
        {
            _visual.Size = new Vector(_picture.Width, _picture.Height);
            _visual.Offset = new Vector3D(_picture.X, _picture.Y, 0);
        }
    }

    private void Import()
    {
        if (_interop is null || _surfaces is not { } surfaces)
        {
            return;
        }

        var properties = new PlatformGraphicsExternalImageProperties
        {
            Width = surfaces.Width,
            Height = surfaces.Height,
            Format = PlatformGraphicsExternalImageFormat.B8G8R8A8UNorm,
            TopLeftOrigin = true,
        };
        var images = ImmutableArray.CreateBuilder<ICompositionImportedGpuImage>(surfaces.Handles.Length);

        foreach (var handle in surfaces.Handles)
        {
            images.Add(_interop.ImportImage(new PlatformHandle(handle, KnownPlatformGraphicsExternalImageHandleTypes.IOSurfaceRef), properties));
        }

        _images = images.MoveToImmutable();
    }

    private async Task ReplaceSurfacesAsync(GameSurfaces? surfaces)
    {
        var oldImages = _images;
        var oldSurfaces = _surfaces;
        _images = [];
        _surfaces = surfaces;
        Import();
        Place(Bounds.Size);

        if (_visual is not null)
        {
            _visual.Visible = surfaces is not null;
        }

        RunningChanged?.Invoke();

        foreach (var image in oldImages)
        {
            await image.DisposeAsync();
        }

        if (oldSurfaces is { } old)
        {
            _link.ReleaseSurfaces(old);
        }
    }

    // Frames of the old surfaces mean nothing to the new ones, where the same slot may already be in use.
    private void ForgetFrames()
    {
        Interlocked.Exchange(ref _pendingSlot, NoSlot);

        lock (_heldLock)
        {
            _held.Clear();
        }
    }

    private void OnSurfacesReceived(GameSurfaces surfaces)
    {
        ForgetFrames();
        Dispatcher.UIThread.Post(async () => await ReplaceSurfacesAsync(surfaces));
    }

    private void OnDisconnected()
    {
        ForgetFrames();
        Dispatcher.UIThread.Post(async () => await ReplaceSurfacesAsync(null));
    }

    // Only the newest frame matters, so one the UI thread has not taken yet goes back unseen.
    private void OnFrameReady(int slot)
    {
        lock (_heldLock)
        {
            if (_isPaused)
            {
                _held.Add(slot);
                return;
            }
        }

        var stale = Interlocked.Exchange(ref _pendingSlot, slot);

        if (stale != NoSlot)
        {
            _link.Release(stale);
            return;
        }

        Dispatcher.UIThread.Post(_show, DispatcherPriority.Render);
    }

    private async void Show()
    {
        var slot = Interlocked.Exchange(ref _pendingSlot, NoSlot);

        if (slot == NoSlot)
        {
            return;
        }

        if (slot >= _images.Length)
        {
            _link.Release(slot);
            return;
        }

        // The game announces a frame only after the GPU finished it, so the first event is already met.
        var value = ++_signalValue;
        await _surface!.UpdateWithTimelineSemaphoresAsync(_images[slot], _wait!, 0, _signal!, value);
        _shownFrames++;

        while (_released!.SignaledValue < value)
        {
            await Task.Delay(s_releasePoll, TimeProvider.System);
        }

        _link.Release(slot);
    }
}
