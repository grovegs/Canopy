using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Engines.Godot;

[SupportedOSPlatform("windows")]
internal sealed unsafe partial class WindowsGodotWindow : IGodotWindow
{
    private const string User = "user32.dll";
    private const uint PopupStyle = 0x80000000;
    private const uint ToolWindowStyle = 0x80;
    private const int HideCommand = 0;
    private const uint QuitMessage = 0x12;
    private const uint LockForeground = 1;
    private const uint UnlockForeground = 2;

    // No move, no other order, not active, and without waiting for the game.
    private const uint ResizeOnly = 0x2 | 0x4 | 0x10 | 0x200 | 0x4000;

    private readonly TaskCompletionSource<(nint Window, uint Thread)> _created;
    private readonly nint _owner;
    private readonly uint _threadId;
    private volatile nint _window;
    private ScreenPoint _pointer;
    private bool _disposed;

    public nint Owner => _owner;

    public WindowsGodotWindow()
    {
        _created = new TaskCompletionSource<(nint Window, uint Thread)>();
        new Thread(Run) { IsBackground = true, Name = "Godot window" }.Start();
        (_owner, _threadId) = _created.Task.GetAwaiter().GetResult();
        _ = LockSetForegroundWindow(LockForeground);
        RememberPointer();
    }

    public void Hide(nint window)
    {
        _ = ShowWindowAsync(window, HideCommand);
        _ = LockSetForegroundWindow(UnlockForeground);
        _window = window;
    }

    public void Resize(GameSize size)
    {
        if (_window is not 0 and var window)
        {
            _ = SetWindowPos(window, 0, 0, 0, size.Width, size.Height, ResizeOnly);
        }
    }

    public void RememberPointer()
    {
        ScreenPoint point;

        if (GetCursorPos(&point) != 0)
        {
            _pointer = point;
        }
    }

    public void ReleasePointer()
    {
        _ = ClipCursor(0);
        _ = SetCursorPos(_pointer.X, _pointer.Y);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ = PostThreadMessageW(_threadId, QuitMessage, 0, 0);
    }

    private void Run()
    {
        var window = CreateWindowExW(ToolWindowStyle, "STATIC", string.Empty, PopupStyle, 0, 0, 1, 1, 0, 0, 0, 0);

        if (window == 0)
        {
            _created.SetException(new IOException(new Win32Exception(Marshal.GetLastPInvokeError()).Message));
            return;
        }

        _created.SetResult((window, GetCurrentThreadId()));
        ThreadMessage message;

        while (GetMessageW(&message, 0, 0, 0) > 0)
        {
            _ = DispatchMessageW(&message);
        }

        _ = DestroyWindow(window);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenPoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ThreadMessage
    {
        public nint Window;
        public uint Message;
        public nint First;
        public nint Second;
        public uint Time;
        public ScreenPoint Point;
        public uint Private;
    }

    [LibraryImport(User, SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(uint extendedStyle, string className, string name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [LibraryImport(User)]
    private static partial int DestroyWindow(nint window);

    [LibraryImport(User)]
    private static partial int GetMessageW(ThreadMessage* message, nint window, uint first, uint last);

    [LibraryImport(User)]
    private static partial nint DispatchMessageW(ThreadMessage* message);

    [LibraryImport(User)]
    private static partial int PostThreadMessageW(uint threadId, uint message, nint first, nint second);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport(User)]
    private static partial int ShowWindowAsync(nint window, int command);

    [LibraryImport(User)]
    private static partial int SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport(User)]
    private static partial int LockSetForegroundWindow(uint code);

    [LibraryImport(User)]
    private static partial int GetCursorPos(ScreenPoint* point);

    [LibraryImport(User)]
    private static partial int SetCursorPos(int x, int y);

    [LibraryImport(User)]
    private static partial int ClipCursor(nint area);
}
