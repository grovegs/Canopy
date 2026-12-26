using System.Diagnostics;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using GroveGames.Canopy.Desktop.Terminals;
using GroveGames.Canopy.Host.Terminals;

namespace GroveGames.Canopy.Desktop.Tests.Terminals;

public sealed class TerminalPaneTests
{
    private const string KittyKeyboard = "\\033[>1u";
    private const string BracketedPaste = "\\033[?2004h";

    private sealed class TestTerminal : IAsyncDisposable
    {
        private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(20);

        private readonly TerminalPane _pane;
        private readonly Window _window;
        private readonly string _received;
        private int _skipped;

        public TerminalPane Pane => _pane;
        public Window Window => _window;
        public byte[] Received => File.Exists(_received) ? File.ReadAllBytes(_received)[_skipped..] : [];

        private TestTerminal(string script, string received)
            : this(new TerminalCommand("/bin/sh", ["-c", script], "/"), received)
        {
        }

        public TestTerminal(TerminalCommand command, string received)
        {
            _received = received;
            _pane = new TerminalPane(command);
            _window = new Window { Width = 900, Height = 500, Content = _pane };
            _window.Show();
            _pane.FocusTerminal();
        }

        public static TestTerminal Run(string script)
        {
            return new TestTerminal(script, string.Empty);
        }

        public static async Task<TestTerminal> RecordAsync(string modes)
        {
            var received = Path.GetTempFileName();
            var terminal = new TestTerminal($"stty raw -echo; printf '{modes}ready'; cat > '{received}'", received);
            await terminal.WaitForAsync(() => terminal.Text().Contains("ready"));
            return terminal;
        }

        public string Text()
        {
            var buffer = _pane.Model.Terminal.Buffer;
            var text = new StringBuilder();

            for (var i = 0; i < buffer.YBase + _pane.Model.Terminal.Rows; i++)
            {
                text.AppendLine(Line(i));
            }

            return text.ToString();
        }

        public string Line(int row)
        {
            return _pane.Model.Terminal.Buffer.Lines[row]?.TranslateToString(true) ?? string.Empty;
        }

        public void Press(Key key, PhysicalKey physicalKey, string? symbol, RawInputModifiers modifiers)
        {
            _window.KeyPress(key, modifiers, physicalKey, symbol);
            _window.KeyRelease(key, modifiers, physicalKey, symbol);
        }

        public async Task<string> ReceiveAsync(int count)
        {
            await WaitForAsync(() => Received.Length >= count);
            await Task.Delay(20);
            var received = Convert.ToHexString(Received);
            _skipped += Received.Length;
            return received;
        }

        public async Task WaitForAsync(Func<bool> condition)
        {
            var watch = Stopwatch.StartNew();

            while (!condition())
            {
                Assert.True(watch.Elapsed < s_timeout, "Timed out. Screen:\n" + Text());
                await Task.Delay(10);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _pane.DisposeAsync();
            _window.Close();

            if (_received.Length > 0)
            {
                File.Delete(_received);
            }
        }
    }

    private static (byte Red, byte Green, byte Blue) ReadPixel(WriteableBitmap bitmap, Point point)
    {
        using var frame = bitmap.Lock();
        var pixel = new byte[4];
        System.Runtime.InteropServices.Marshal.Copy(frame.Address + ((int)point.Y * frame.RowBytes) + ((int)point.X * 4), pixel, 0, 4);
        return frame.Format == PixelFormats.Bgra8888 ? (pixel[2], pixel[1], pixel[0]) : (pixel[0], pixel[1], pixel[2]);
    }

    [Fact]
    public Task Output_Truecolor_IsDrawnExactly()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            await using var terminal = TestTerminal.Run("printf '\\033[48;2;255;100;0m    \\033[0m ready'; sleep 30");
            await terminal.WaitForAsync(() => terminal.Text().Contains("ready"));
            await Task.Delay(100);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();

            using var frame = terminal.Window.CaptureRenderedFrame()!;
            var origin = terminal.Pane.Control.TranslatePoint(new Point(12, 8), terminal.Window)!.Value;

            Assert.Equal((255, 100, 0), ReadPixel(frame, origin));
        });
    }

    [Theory]
    [InlineData(Key.C, PhysicalKey.C, "c", RawInputModifiers.Control, "", "03")]
    [InlineData(Key.D, PhysicalKey.D, "d", RawInputModifiers.Control, "", "04")]
    [InlineData(Key.R, PhysicalKey.R, "r", RawInputModifiers.Control, "", "12")]
    [InlineData(Key.Escape, PhysicalKey.Escape, null, RawInputModifiers.None, "", "1B")]
    [InlineData(Key.Tab, PhysicalKey.Tab, null, RawInputModifiers.None, "", "09")]
    [InlineData(Key.Tab, PhysicalKey.Tab, null, RawInputModifiers.Shift, "", "1B5B5A")]
    [InlineData(Key.Enter, PhysicalKey.Enter, "\r", RawInputModifiers.None, "", "0D")]
    [InlineData(Key.Back, PhysicalKey.Backspace, "\b", RawInputModifiers.None, "", "7F")]
    [InlineData(Key.Up, PhysicalKey.ArrowUp, null, RawInputModifiers.None, "", "1B5B41")]
    [InlineData(Key.Left, PhysicalKey.ArrowLeft, null, RawInputModifiers.Meta, "", "01")]
    [InlineData(Key.Right, PhysicalKey.ArrowRight, null, RawInputModifiers.Meta, "", "05")]
    [InlineData(Key.Back, PhysicalKey.Backspace, "\b", RawInputModifiers.Meta, "", "15")]
    [InlineData(Key.Enter, PhysicalKey.Enter, "\r", RawInputModifiers.Shift, KittyKeyboard, "1B5B31333B3275")]
    [InlineData(Key.Escape, PhysicalKey.Escape, null, RawInputModifiers.None, KittyKeyboard, "1B5B323775")]
    public Task Key_Pressed_SendsItsEncoding(Key key, PhysicalKey physicalKey, string? symbol, RawInputModifiers modifiers, string modes, string expected)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            await using var terminal = await TestTerminal.RecordAsync(modes);

            terminal.Press(key, physicalKey, symbol, modifiers);

            Assert.Equal(expected, await terminal.ReceiveAsync(expected.Length / 2));
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData(KittyKeyboard)]
    public Task Key_OptionComposesASymbol_SendsOnlyTheSymbol(string modes)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            await using var terminal = await TestTerminal.RecordAsync(modes);

            terminal.Window.KeyPress(Key.Q, RawInputModifiers.Alt, PhysicalKey.Q, "@");
            terminal.Window.KeyTextInput("@");
            terminal.Window.KeyRelease(Key.Q, RawInputModifiers.Alt, PhysicalKey.Q, "@");

            Assert.Equal("40", await terminal.ReceiveAsync(1));
        });
    }

    [Fact]
    public Task Text_Turkish_IsSentAsUtf8()
    {
        const string Typed = "ığüşöçİĞÜŞÖÇ€";

        return HeadlessApplication.RunAsync(async () =>
        {
            await using var terminal = await TestTerminal.RecordAsync("");

            foreach (var character in Typed)
            {
                terminal.Window.KeyTextInput(character.ToString());
            }

            Assert.Equal(Convert.ToHexString(Encoding.UTF8.GetBytes(Typed)), await terminal.ReceiveAsync(Encoding.UTF8.GetByteCount(Typed)));
        });
    }

    [Fact]
    public Task Focus_Terminal_OffersAnInputMethodClient()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            await using var terminal = await TestTerminal.RecordAsync("");
            var request = new Avalonia.Input.TextInput.TextInputMethodClientRequestedEventArgs { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };

            terminal.Pane.Control.RaiseEvent(request);

            Assert.NotNull(request.Client);
            Assert.True(request.Client.CursorRectangle.Width > 0);
        });
    }

    [Fact]
    public Task Paste_LargeMultilineText_ArrivesWholeAndBracketed()
    {
        var text = string.Concat(Enumerable.Range(0, 4000).Select(i => $"{i}: ağaç ığdır çöğür ÜĞİŞÇÖ 😀\n"));

        return HeadlessApplication.RunAsync(async () =>
        {
            await using var terminal = await TestTerminal.RecordAsync(BracketedPaste);
            await terminal.Window.Clipboard!.SetTextAsync(text);

            terminal.Press(Key.V, PhysicalKey.V, "v", RawInputModifiers.Meta);
            await terminal.WaitForAsync(() => terminal.Received.Length >= Encoding.UTF8.GetByteCount(text) + 12);

            Assert.Equal("\e[200~" + text + "\e[201~", Encoding.UTF8.GetString(terminal.Received).Replace('\r', '\n'));
        });
    }

    [Fact]
    public Task Copy_AfterPressingCommand_KeepsTheSelection()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            await using var terminal = await TestTerminal.RecordAsync("");
            terminal.Press(Key.A, PhysicalKey.A, "a", RawInputModifiers.Meta);

            terminal.Window.KeyPress(Key.LWin, RawInputModifiers.Meta, PhysicalKey.MetaLeft, null);
            terminal.Press(Key.C, PhysicalKey.C, "c", RawInputModifiers.Meta);
            await Task.Delay(50);

            Assert.Contains("ready", await terminal.Window.Clipboard!.TryGetTextAsync());
        });
    }

    [Fact]
    public Task Resize_Repeatedly_KeepsLongLinesAndTellsTheProgram()
    {
        var line = "start" + new string('x', 150) + "end";

        return HeadlessApplication.RunAsync(async () =>
        {
            await using var terminal = TestTerminal.Run($"printf '{line}\\r\\nready'; read answer; stty size; sleep 30");
            await terminal.WaitForAsync(() => terminal.Text().Contains("ready"));

            for (var i = 0; i < 40; i++)
            {
                terminal.Window.Width = 500 + (i * 13 % 600);
                terminal.Window.Height = 300 + (i * 29 % 400);
                await Task.Delay(5);
            }

            await Task.Delay(50);
            var size = $"{terminal.Pane.Model.Terminal.Rows} {terminal.Pane.Model.Terminal.Cols}";
            terminal.Press(Key.Enter, PhysicalKey.Enter, "\r", RawInputModifiers.None);
            await terminal.WaitForAsync(() => terminal.Text().Contains(size));

            Assert.Contains(line, terminal.Text().ReplaceLineEndings(""));
        });
    }

    [Fact]
    public Task Scrollback_FirstLine_DoesNotChangeTheColumns()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            await using var terminal = TestTerminal.Run("read answer; seq 1 200; printf ready; sleep 30");
            await terminal.WaitForAsync(() => terminal.Pane.Session is not null);
            var columns = terminal.Pane.Model.Terminal.Cols;

            terminal.Press(Key.Enter, PhysicalKey.Enter, "\r", RawInputModifiers.None);
            await terminal.WaitForAsync(() => terminal.Text().Contains("ready"));
            await Task.Delay(50);

            Assert.True(terminal.Pane.Model.CanScroll);
            Assert.Equal(columns, terminal.Pane.Model.Terminal.Cols);
        });
    }

    [Fact]
    public Task Flood_WhileReadingBack_KeepsTheUiResponsiveAndTheViewStill()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            await using var terminal = TestTerminal.Run("read answer; seq 1 60000; printf 'ready\\r\\n'; read answer; seq 100000 100400; printf 'done\\r\\n'; sleep 30");
            await terminal.WaitForAsync(() => terminal.Pane.Session is not null);
            await Task.Delay(300);
            terminal.Press(Key.Enter, PhysicalKey.Enter, "\r", RawInputModifiers.None);
            var worst = TimeSpan.Zero;
            var buffer = terminal.Pane.Model.Terminal.Buffer;

            while (!terminal.Line(Math.Max(buffer.YBase + buffer.Y - 1, 0)).Contains("ready"))
            {
                var started = Stopwatch.GetTimestamp();
                await Task.Run(async () => await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Input));
                var elapsed = Stopwatch.GetElapsedTime(started);
                worst = elapsed > worst ? elapsed : worst;
                await Task.Delay(2);
            }

            terminal.Window.MouseWheel(new Point(300, 200), new Vector(0, 10));
            var top = terminal.Line(buffer.YDisp);
            terminal.Pane.Session!.Write("\r"u8);
            await terminal.WaitForAsync(() => terminal.Line(Math.Max(buffer.YBase + buffer.Y - 1, 0)).Contains("done"));

            Assert.Equal(top, terminal.Line(buffer.YDisp));
            Assert.True(worst < TimeSpan.FromMilliseconds(250), $"The UI thread was busy for {worst.TotalMilliseconds:0} ms.");
        });
    }

    [Fact]
    public Task Exit_Program_IsReportedInTheTerminal()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            await using var terminal = TestTerminal.Run("exit 3");

            await terminal.WaitForAsync(() => terminal.Text().Contains("[Process exited with code 3]"));
        });
    }

    [Fact]
    public Task Start_MissingProgram_IsReportedInTheTerminal()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            await using var terminal = new TestTerminal(new TerminalCommand("/nonexistent/program", [], "/"), string.Empty);

            await terminal.WaitForAsync(() => terminal.Text().Trim().Length > 0);
        });
    }
}
