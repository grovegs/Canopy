using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Engines.Godot;

[SupportedOSPlatform("linux")]
internal sealed unsafe partial class LinuxGodotWindow : IGodotWindow
{
    private const string Library = "libX11.so.6";

    private const int CreateNotify = 16;
    private const int EventLength = 24;
    private const int CreatedWindow = 5;
    private const nint SubstructureNotify = 1 << 19;
    private const nuint OverrideRedirect = 1 << 9;
    private const int AttributesLength = 14;
    private const int OverrideRedirectAttribute = 11;
    private static readonly delegate* unmanaged[Cdecl]<nint, nint, int> s_nextHandler;
    private static ImmutableHashSet<nint> s_displays = [];

    private readonly Lock _lock;
    private readonly nint _display;
    private readonly nint _root;
    private readonly nint _owner;
    private nint _window;
    private int _pointerX;
    private int _pointerY;
    private bool _disposed;

    public nint Owner => _owner;

    // Xlib ends the program at an error it knows no handler for, and a game may end at any time.
    static LinuxGodotWindow()
    {
        if (NativeLibrary.TryLoad(Library, out _))
        {
            s_nextHandler = XSetErrorHandler(&OnError);
        }
    }

    public LinuxGodotWindow()
    {
        _lock = new Lock();

        try
        {
            _display = XOpenDisplay(0);
        }
        catch (DllNotFoundException exception)
        {
            throw new IOException("Godot games need X11 or XWayland.", exception);
        }

        if (_display == 0)
        {
            throw new IOException("Godot games need X11 or XWayland.");
        }

        _root = XDefaultRootWindow(_display);
        _owner = XCreateSimpleWindow(_display, _root, 0, 0, 1, 1, 0, 0, 0);
        ImmutableInterlocked.Update(ref s_displays, static (displays, display) => displays.Add(display), _display);
        _ = XSelectInput(_display, _root, SubstructureNotify);
        _ = XSync(_display, 0);
        RememberPointer();
        new Thread(KeepWindowAway) { IsBackground = true, Name = "Godot window" }.Start();
    }

    public void Hide(nint window)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _window = window;
            _ = XSelectInput(_display, _root, 0);
            _ = XWithdrawWindow(_display, window, XDefaultScreen(_display));
            _ = XSync(_display, 1);
        }
    }

    public void Resize(GameSize size)
    {
        lock (_lock)
        {
            if (_disposed || _window == 0)
            {
                return;
            }

            _ = XResizeWindow(_display, _window, (uint)size.Width, (uint)size.Height);
            _ = XFlush(_display);
        }
    }

    public void RememberPointer()
    {
        lock (_lock)
        {
            if (!_disposed)
            {
                nint ignored;
                int x;
                int y;
                uint mask;

                fixed (int* rootX = &_pointerX, rootY = &_pointerY)
                {
                    _ = XQueryPointer(_display, _root, &ignored, &ignored, rootX, rootY, &x, &y, &mask);
                }
            }
        }
    }

    public void ReleasePointer()
    {
        lock (_lock)
        {
            if (!_disposed)
            {
                _ = XWarpPointer(_display, 0, _root, 0, 0, 0, 0, _pointerX, _pointerY);
                _ = XFlush(_display);
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _ = XDestroyWindow(_display, _owner);
            _ = XCloseDisplay(_display);
            ImmutableInterlocked.Update(ref s_displays, static (displays, display) => displays.Remove(display), _display);
        }
    }

    // A window manager would move the window onto the screen and give it the keyboard. It leaves a window with override redirect alone.
    private void KeepWindowAway()
    {
        var created = new List<nint>();
        var content = stackalloc nint[EventLength];
        var attributes = stackalloc nint[AttributesLength];
        *(int*)(attributes + OverrideRedirectAttribute) = 1;

        while (true)
        {
            lock (_lock)
            {
                if (_disposed || _window != 0)
                {
                    return;
                }

                while (XPending(_display) > 0)
                {
                    _ = XNextEvent(_display, content);

                    if (*(int*)content == CreateNotify)
                    {
                        created.Add(content[CreatedWindow]);
                    }
                }

                foreach (var window in created)
                {
                    nint owner;

                    if (XGetTransientForHint(_display, window, &owner) != 0 && owner == _owner)
                    {
                        _ = XChangeWindowAttributes(_display, window, OverrideRedirect, attributes);
                        _ = XFlush(_display);
                        created.Remove(window);
                        break;
                    }
                }
            }

            Thread.Sleep(1);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnError(nint display, nint error)
    {
        return s_displays.Contains(display) ? 0 : s_nextHandler(display, error);
    }

    [LibraryImport(Library)]
    private static partial nint XOpenDisplay(nint name);

    [LibraryImport(Library)]
    private static partial int XCloseDisplay(nint display);

    [LibraryImport(Library)]
    private static partial nint XDefaultRootWindow(nint display);

    [LibraryImport(Library)]
    private static partial int XDefaultScreen(nint display);

    [LibraryImport(Library)]
    private static partial nint XCreateSimpleWindow(nint display, nint parent, int x, int y, uint width, uint height, uint borderWidth, nuint border, nuint background);

    [LibraryImport(Library)]
    private static partial int XDestroyWindow(nint display, nint window);

    [LibraryImport(Library)]
    private static partial int XSelectInput(nint display, nint window, nint events);

    [LibraryImport(Library)]
    private static partial int XPending(nint display);

    [LibraryImport(Library)]
    private static partial int XNextEvent(nint display, nint* content);

    [LibraryImport(Library)]
    private static partial int XGetTransientForHint(nint display, nint window, nint* owner);

    [LibraryImport(Library)]
    private static partial int XChangeWindowAttributes(nint display, nint window, nuint mask, nint* attributes);

    [LibraryImport(Library)]
    private static partial int XWithdrawWindow(nint display, nint window, int screen);

    [LibraryImport(Library)]
    private static partial int XResizeWindow(nint display, nint window, uint width, uint height);

    [LibraryImport(Library)]
    private static partial int XQueryPointer(nint display, nint window, nint* root, nint* child, int* rootX, int* rootY, int* x, int* y, uint* mask);

    [LibraryImport(Library)]
    private static partial int XWarpPointer(nint display, nint source, nint target, int sourceX, int sourceY, uint sourceWidth, uint sourceHeight, int x, int y);

    [LibraryImport(Library)]
    private static partial int XSync(nint display, int discard);

    [LibraryImport(Library)]
    private static partial int XFlush(nint display);

    [LibraryImport(Library)]
    private static partial delegate* unmanaged[Cdecl]<nint, nint, int> XSetErrorHandler(delegate* unmanaged[Cdecl]<nint, nint, int> handler);
}
