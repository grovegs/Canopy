using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using SvcSystems.UI.Terminal;

namespace TerminalSpike;

/// <summary>The terminal control wired to a PTY, plus the macOS shortcuts the control leaves to its host.</summary>
public sealed class TerminalPane : UserControl
{
    private static readonly byte[] s_lineStart = [0x01];
    private static readonly byte[] s_lineEnd = [0x05];
    private static readonly byte[] s_deleteLine = [0x15];

    private readonly string _file;
    private readonly string[] _arguments;
    private readonly string _directory;
    private PtySession? _session;
    private bool _starting;

    public TerminalPane(string file, string[] arguments, string directory)
    {
        _file = file;
        _arguments = arguments;
        _directory = directory;

        Model = new TerminalControlModel(new TerminalOptions { Scrollback = 10_000, TermName = "xterm-256color" })
        {
            // Turkish and most European layouts type @ # { } [ ] with Option, so it must compose, not act as Meta.
            OptionAsMetaKey = false,
        };
        Terminal = new ComposingTerminalControl
        {
            Model = Model,
            FontFamily = new FontFamily("Menlo"),
            FontSize = 13,
            RightClickAction = RightClickAction.CopyOrPaste,
        };

        // The scroll bar would appear with the first line of scrollback and take two columns away mid-session.
        // The control resets the bar's visibility itself, so reserve the column instead.
        Terminal.ColumnDefinitions[1].MinWidth = 16;

        Background = new SolidColorBrush(Color.FromRgb(0x16, 0x18, 0x1d));
        Padding = new Thickness(8, 6, 2, 6);
        Content = Terminal;

        Model.UserInput += (_, e) => _session?.Write(e.Data);
        Model.SizeChanged += OnSizeChanged;
        if (Program.UseInputMethod)
        {
            var client = new TerminalInputClient(Terminal);
            Terminal.AddHandler(InputElement.TextInputMethodClientRequestedEvent, (_, e) => e.Client = client);
            Terminal.LayoutUpdated += (_, _) => client.MoveCursor();
        }

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    public TerminalControlModel Model { get; }

    public TerminalControl Terminal { get; }

    public PtySession? Session => _session;

    public (TimeSpan Time, int Bytes) SlowestFeed { get; private set; }

    public event Action<string>? StatusChanged;

    /// <summary>Raw output as fed to the control, for replaying it in another emulator.</summary>
    public event Action<ReadOnlyMemory<byte>>? Fed;

    private async void OnSizeChanged(object? sender, TerminalSizeChangedEventArgs e)
    {
        StatusChanged?.Invoke($"{e.Cols}×{e.Rows}");
        if (_session is not null)
        {
            _session.Resize(e.Cols, e.Rows);
            return;
        }

        if (_starting)
        {
            return;
        }

        // Start once the real size is known, so the program never draws for a wrong width.
        _starting = true;
        try
        {
            var session = await PtySession.StartAsync(_file, _arguments, _directory, e.Cols, e.Rows);
            session.Exited += code => Dispatcher.UIThread.Post(() => StatusChanged?.Invoke($"exited ({code})"));
            _session = session;
            session.Resize(Model.Terminal.Cols, Model.Terminal.Rows);
            session.Run(FeedAsync);
        }
        catch (Exception exception)
        {
            Model.Feed($"Could not start {_file}: {exception.Message}\r\n");
        }
    }

    // Below Input priority: keys and scrolling stay responsive while output floods in.
    private async Task FeedAsync(byte[] buffer, int count)
    {
        await Dispatcher.UIThread.InvokeAsync(() => Feed(buffer, count), DispatcherPriority.Background);
    }

    private void Feed(byte[] buffer, int count)
    {
        var screen = Model.Terminal.Buffer;
        var reading = !screen.IsAtBottom;
        var trimmed = screen.TrimmedLines;
        Fed?.Invoke(buffer.AsMemory(0, count));
        var started = Stopwatch.GetTimestamp();
        Model.Feed(buffer, count);
        var elapsed = Stopwatch.GetElapsedTime(started);
        if (elapsed > SlowestFeed.Time)
        {
            SlowestFeed = (elapsed, count);
        }

        // Once scrollback is full every new line drops the oldest one. The control keeps the row index, so
        // the text being read would slide away; follow it instead.
        if (reading && ReferenceEquals(screen, Model.Terminal.Buffer) && screen.TrimmedLines != trimmed)
        {
            Model.ScrollToYDisp(screen.YDisp - (int)(screen.TrimmedLines - trimmed));
        }
    }

    private async void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        // The control clears the selection on every key, even a bare Cmd, which would make Cmd+C useless.
        if (e.Key is Key.LWin or Key.RWin or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt)
        {
            e.Handled = !Model.Terminal.Engine.KittyKeyboardActive || e.Key is Key.LWin or Key.RWin;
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
                await Terminal.CopySelectionAsync();
                break;
            case Key.V:
                await Terminal.PasteFromClipboardAsync();
                break;
            case Key.A:
                Terminal.SelectAll();
                break;
            case Key.Left:
                Model.Send(s_lineStart);
                break;
            case Key.Right:
                Model.Send(s_lineEnd);
                break;
            case Key.Back:
                Model.Send(s_deleteLine);
                break;
            case Key.OemPlus or Key.Add:
                Terminal.FontSize = Math.Min(Terminal.FontSize + 1, 32);
                break;
            case Key.OemMinus or Key.Subtract:
                Terminal.FontSize = Math.Max(Terminal.FontSize - 1, 7);
                break;
            default:
                e.Handled = false;
                break;
        }
    }
}
