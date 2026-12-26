using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using GroveGames.Canopy.Host.Terminals;
using SvcSystems.UI.Terminal;

namespace GroveGames.Canopy.Desktop.Terminals;

internal sealed class TerminalPane : Decorator, IAsyncDisposable
{
    private const int ScrollbackLines = 10_000;
    private const int ScrollBarWidth = 16;
    private const double DefaultFontSize = 13;
    private const double MinimumFontSize = 7;
    private const double MaximumFontSize = 32;
    private const string FontFamilies = "Menlo, Cascadia Mono, DejaVu Sans Mono, monospace";

    private static ReadOnlySpan<byte> LineStart => [0x01];
    private static ReadOnlySpan<byte> LineEnd => [0x05];
    private static ReadOnlySpan<byte> DeleteLine => [0x15];

    private readonly TerminalCommand _command;
    private readonly TerminalControlModel _model;
    private readonly ComposingTerminalControl _control;
    private readonly TerminalInputMethodClient _inputMethodClient;
    private readonly CancellationTokenSource _disposeSource;
    private TerminalSession? _session;
    private Task _starting;
    private bool _isStarted;
    private bool _disposed;

    public TerminalControlModel Model => _model;
    public TerminalControl Control => _control;
    public TerminalSession? Session => _session;

    public TerminalPane(TerminalCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        _command = command;
        _disposeSource = new CancellationTokenSource();
        _starting = Task.CompletedTask;
        _model = new TerminalControlModel(new TerminalOptions { Scrollback = ScrollbackLines, TermName = "xterm-256color" })
        {
            OptionAsMetaKey = false
        };
        _control = new ComposingTerminalControl
        {
            Model = _model,
            FontFamily = new FontFamily(FontFamilies),
            FontSize = DefaultFontSize,
            RightClickAction = RightClickAction.CopyOrPaste
        };
        _inputMethodClient = new TerminalInputMethodClient(_control, _model);

        // Reserved, or the first line of scrollback takes two columns away from the running program.
        _control.ColumnDefinitions[1].MinWidth = ScrollBarWidth;

        _control.AddHandler(TextInputMethodClientRequestedEvent, OnInputMethodClientRequested);
        _control.LayoutUpdated += OnControlLayoutUpdated;
        _model.UserInput += OnUserInput;
        _model.SizeChanged += OnSizeChanged;
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        Child = _control;
    }

    public void FocusTerminal()
    {
        _control.Focus();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _disposeSource.CancelAsync();
        await _starting;

        if (_session is not null)
        {
            await _session.DisposeAsync();
        }

        _model.Dispose();
        _disposeSource.Dispose();
    }

    private void OnInputMethodClientRequested(object? sender, TextInputMethodClientRequestedEventArgs e)
    {
        e.Client = _inputMethodClient;
    }

    private void OnControlLayoutUpdated(object? sender, EventArgs e)
    {
        _inputMethodClient.NotifyCursorMoved();
    }

    private void OnUserInput(object? sender, TerminalUserInputEventArgs e)
    {
        _session?.Write(e.Data.Span);
    }

    private void OnSizeChanged(object? sender, TerminalSizeChangedEventArgs e)
    {
        if (_session is not null)
        {
            _session.Resize(e.Cols, e.Rows);
            return;
        }

        // Started only now, so the program never draws for a size the pane does not have.
        if (!_isStarted && !_disposed)
        {
            _isStarted = true;
            _starting = StartSessionAsync(e.Cols, e.Rows);
        }
    }

    private async Task StartSessionAsync(int columns, int rows)
    {
        try
        {
            _session = await TerminalSession.StartAsync(_command, columns, rows, _disposeSource.Token);

            if (_disposed)
            {
                return;
            }

            _session.Resize(_model.Terminal.Cols, _model.Terminal.Rows);
            _session.Start(FeedAsync);
            _ = ReportExitAsync(_session);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _model.Feed($"Could not start {_command.FileName}: {exception.Message}\r\n");
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task ReportExitAsync(TerminalSession session)
    {
        var exitCode = await session.Exited;

        if (!_disposed)
        {
            _model.Feed($"\r\n[Process exited with code {exitCode}]\r\n");
        }
    }

    private async ValueTask FeedAsync(ReadOnlyMemory<byte> data)
    {
        // Below input priority, so typing and scrolling stay responsive while output floods in.
        await Dispatcher.UIThread.InvokeAsync(() => Feed(data), DispatcherPriority.Background, _disposeSource.Token);
    }

    private void Feed(ReadOnlyMemory<byte> data)
    {
        if (_disposed || !MemoryMarshal.TryGetArray(data, out var segment) || segment.Array is null)
        {
            return;
        }

        var buffer = _model.Terminal.Buffer;
        var isReadingBack = !buffer.IsAtBottom;
        var trimmedLines = buffer.TrimmedLines;
        _model.Feed(segment.Array, segment.Count);

        // A full scrollback drops its oldest lines, which would slide the text being read out of view.
        if (isReadingBack && ReferenceEquals(buffer, _model.Terminal.Buffer) && buffer.TrimmedLines != trimmedLines)
        {
            _model.ScrollToYDisp(buffer.YDisp - (int)(buffer.TrimmedLines - trimmedLines));
        }
    }

    private async void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        // The control clears the selection on any key, so a bare modifier must not reach it before Cmd+C.
        if (e.Key is Key.LWin or Key.RWin)
        {
            e.Handled = true;
            return;
        }

        if (e.Key is Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt)
        {
            e.Handled = !_model.Terminal.Engine.KittyKeyboardActive;
            return;
        }

        if (e.KeyModifiers != KeyModifiers.Meta)
        {
            return;
        }

        e.Handled = true;

        switch (e.Key)
        {
            case Key.C:
                await _control.CopySelectionAsync();
                break;
            case Key.V:
                await _control.PasteFromClipboardAsync();
                break;
            case Key.A:
                _control.SelectAll();
                break;
            case Key.Left:
                _session?.Write(LineStart);
                break;
            case Key.Right:
                _session?.Write(LineEnd);
                break;
            case Key.Back:
                _session?.Write(DeleteLine);
                break;
            case Key.OemPlus or Key.Add:
                _control.FontSize = Math.Min(_control.FontSize + 1, MaximumFontSize);
                break;
            case Key.OemMinus or Key.Subtract:
                _control.FontSize = Math.Max(_control.FontSize - 1, MinimumFontSize);
                break;
            case Key.D0:
                _control.FontSize = DefaultFontSize;
                break;
            default:
                e.Handled = false;
                break;
        }
    }
}
