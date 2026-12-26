using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using TerminalSpike;

// Usage: Checks OUTPUT_DIR [name ...]
var output = Path.GetFullPath(args[0]);
Directory.CreateDirectory(output);
var all = new (string Name, Func<Checks, Task> Run)[]
{
    ("colors", c => c.Colors()), ("keys", c => c.Keys()), ("paste", c => c.Paste()),
    ("turkish", c => c.Turkish()), ("resize", c => c.Resize()), ("scroll", c => c.Scroll()),
};
AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
var checks = new Checks(output);
if (args.Length > 2 && args[1] == "drive")
{
    // Checks OUT drive STEPS_FILE CWD COMMAND ARGS...
    _ = Drive.Run(output, args[2], args[3], args[4], args[5..]).ContinueWith(
        t => { if (t.Exception is not null) Console.WriteLine(t.Exception); Dispatcher.UIThread.BeginInvokeShutdown(DispatcherPriority.Send); }, TaskScheduler.Default);
    Dispatcher.UIThread.MainLoop(CancellationToken.None);
    return 0;
}

var main = RunAll();
_ = main.ContinueWith(_ => Dispatcher.UIThread.BeginInvokeShutdown(DispatcherPriority.Send), TaskScheduler.Default);
Dispatcher.UIThread.MainLoop(CancellationToken.None);
Console.WriteLine($"{checks.Passed} passed, {checks.Failed} failed");
return checks.Failed == 0 ? 0 : 1;

async Task RunAll()
{
    foreach (var (name, run) in all)
    {
        if (args.Length > 1 && !args[1..].Contains(name)) continue;
        Console.WriteLine($"== {name}");
        try { await run(checks); }
        catch (Exception e) { checks.Check(name + " threw", false, e.ToString()); }
    }
}

sealed class Checks(string output)
{
    private static readonly string s_recorder = Path.Combine(AppContext.BaseDirectory, "record.py");
    public int Passed, Failed;

    public void Check(string name, bool ok, string detail = "")
    {
        if (ok) Passed++; else Failed++;
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}{(detail.Length > 0 ? " — " + detail : "")}");
    }

    public async Task Colors()
    {
        const string Script = "import sys\nw=sys.stdout.write\n"
            + "w('\\x1b[48;2;255;100;0m    \\x1b[48;2;0;128;255m    \\x1b[0m truecolor\\r\\n')\n"
            + "w(''.join('\\x1b[48;5;%dm  '%i for i in range(16))+'\\x1b[0m\\r\\n')\n"
            + "w(''.join('\\x1b[48;5;%dm '%i for i in range(16,88))+'\\x1b[0m\\r\\n')\n"
            + "w('\\x1b[1mbold\\x1b[0m \\x1b[2mdim\\x1b[0m \\x1b[3mitalic\\x1b[0m \\x1b[4munder\\x1b[0m \\x1b[4:3mcurly\\x1b[0m \\x1b[7minverse\\x1b[0m \\x1b[9mstrike\\x1b[0m \\x1b[31mred \\x1b[32mgreen \\x1b[34mblue\\x1b[0m\\r\\n')\n"
            + "w('\\u256d\\u2500\\u2500\\u256e \\u2588\\u2593\\u2592\\u2591 \\u23fa \\u273b \\u2714 \\U0001F600\\r\\n\\u2502  \\u2502\\r\\n\\u2570\\u2500\\u2500\\u256f\\r\\nREADY\\r\\n')\n"
            + "sys.stdout.flush()\nimport time;time.sleep(30)";
        using var t = await Open("/usr/bin/env", ["python3", "-I", "-c", Script]);
        await t.WaitFor("READY");
        var frame = await t.Capture(Path.Combine(output, "colors.png"));
        var origin = t.Pane.Terminal.TranslatePoint(default, t.Window)!.Value;
        var cell = t.CellSize;
        var orange = Pixel(frame, origin.X + cell.Width * 2, origin.Y + cell.Height / 2);
        var blue = Pixel(frame, origin.X + cell.Width * 6, origin.Y + cell.Height / 2);
        Check("truecolor background", orange == (255, 100, 0) && blue == (0, 128, 255), $"{orange} {blue}");
    }

    public async Task Keys()
    {
        using (var t = await Record(""))
        {
            await t.Expect("Ctrl+C", "03", () => t.Key(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c"), this);
            await t.Expect("Ctrl+R", "12", () => t.Key(Key.R, RawInputModifiers.Control, PhysicalKey.R, "r"), this);
            await t.Expect("Ctrl+D", "04", () => t.Key(Key.D, RawInputModifiers.Control, PhysicalKey.D, "d"), this);
            await t.Expect("Ctrl+O", "0F", () => t.Key(Key.O, RawInputModifiers.Control, PhysicalKey.O, "o"), this);
            await t.Expect("Esc", "1B", () => t.Key(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null), this);
            await t.Expect("Tab", "09", () => t.Key(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null), this);
            await t.Expect("Shift+Tab", "1B5B5A", () => t.Key(Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null), this);
            await t.Expect("Enter", "0D", () => t.Key(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r"), this);
            await t.Expect("Backspace", "7F", () => t.Key(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, "\b"), this);
            await t.Expect("Up", "1B5B41", () => t.Key(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null), this);
            await t.Expect("Cmd+Left", "01", () => t.Key(Key.Left, RawInputModifiers.Meta, PhysicalKey.ArrowLeft, null), this);
        }

        // Claude Code turns this protocol on; without it Shift+Enter can't be told from Enter.
        using (var t = await Record("\\x1b[>1u"))
        {
            await t.Expect("kitty Shift+Enter", "1B5B31333B3275", () => t.Key(Key.Enter, RawInputModifiers.Shift, PhysicalKey.Enter, "\r"), this);
            await t.Expect("kitty Esc", "1B5B323775", () => t.Key(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null), this);
        }
    }

    public async Task Paste()
    {
        var text = string.Concat(Enumerable.Range(0, 4000).Select(i => $"{i}: Şu ağaçtaki ığdır çöğür ÜĞİŞÇÖ 😀\n"));
        using var t = await Record("\\x1b[?2004h");
        await t.Window.Clipboard!.SetTextAsync(text);
        var watch = Stopwatch.StartNew();
        t.Key(Key.V, RawInputModifiers.Meta, PhysicalKey.V, "v");
        var expected = Encoding.UTF8.GetByteCount(text) + 12;
        await t.WaitForBytes(expected);
        var got = t.Received;
        var inner = got.AsSpan(6, Math.Max(0, got.Length - 12));
        var normalized = Encoding.UTF8.GetString(inner).Replace('\r', '\n');
        Check("bracketed paste intact", Encoding.ASCII.GetString(got, 1, 5) == "[200~" && normalized == text,
            $"{got.Length:N0}/{expected:N0} bytes in {watch.ElapsedMilliseconds} ms");
    }

    public async Task Turkish()
    {
        const string Text = "ığüşöç IİĞÜŞÖÇ â î û – ağaç, İstanbul, ışık";
        using (var t = await Record(""))
        {
            foreach (var c in "ğüşıöçİĞ€") { t.Window.KeyTextInput(c.ToString()); }
            await t.WaitForBytes(Encoding.UTF8.GetByteCount("ğüşıöçİĞ€"));
            Check("typed Turkish", Encoding.UTF8.GetString(t.Received) == "ğüşıöçİĞ€", Encoding.UTF8.GetString(t.Received));
            t.Truncate();
            await t.Expect("Option composes @", "40", () => t.Key(Key.Q, RawInputModifiers.Alt, PhysicalKey.Q, "@", "@"), this);
            await t.Expect("Option composes #", "23", () => t.Key(Key.D3, RawInputModifiers.Alt, PhysicalKey.Digit3, "#", "#"), this);
        }

        using (var t = await Record("\\x1b[>1u"))
        {
            await t.Expect("kitty: Option composes @", "40", () => t.Key(Key.Q, RawInputModifiers.Alt, PhysicalKey.Q, "@", "@"), this);
            t.Truncate();
            t.Window.KeyTextInput("ş");
            await t.WaitForBytes(2);
            Check("kitty: typed ş", Encoding.UTF8.GetString(t.Received) == "ş");
        }

        // One byte at a time: every multi-byte character is split across reads.
        var script = "import os,sys,time\nfor b in '" + Text + "\\r\\nREADY\\r\\n'.encode():\n os.write(1,bytes([b]));time.sleep(0.002)\ntime.sleep(30)";
        using (var t = await Open("/usr/bin/env", ["python3", "-I", "-c", script]))
        {
            await t.WaitFor("READY");
            Check("UTF-8 split across reads", t.Text.Contains(Text), t.Text.Split('\n')[0].Trim());
            await t.Capture(Path.Combine(output, "turkish.png"));
        }
    }

    public async Task Resize()
    {
        using var t = await Record("");
        t.Pane.Model.Feed("long:" + new string('x', 150) + ":end\r\n");
        for (var i = 0; i < 40; i++)
        {
            t.Window.Width = 500 + i * 13 % 600;
            t.Window.Height = 300 + i * 29 % 400;
            await Task.Delay(15);
        }

        t.Window.Width = 900;
        t.Window.Height = 500;
        await Task.Delay(500);
        var expected = $"SIZE {t.Pane.Model.Terminal.Cols}x{t.Pane.Model.Terminal.Rows}";
        Check("program sees final size", t.Text.TrimEnd().EndsWith(expected), expected);
        var joined = t.Text.Replace("\r", "").Replace("\n", "");
        Check("long line survives 40 resizes", joined.Contains("long:" + new string('x', 150) + ":end"),
            $"{joined.Count(c => c == 'x')} of ~150 x left");
        await t.Capture(Path.Combine(output, "resize.png"));
    }

    public async Task Scroll()
    {
        const int Lines = 100_000;
        using var t = await Open("/usr/bin/env", ["python3", "-I", "-c",
            $"import sys,time\ntime.sleep(1)\nfor i in range({Lines}): print('\\x1b[3%dm%06d\\x1b[0m output line ğüşiöç ipsum dolor sit amet' % (i%8, i))\nprint('READY');sys.stdout.flush()\nfor i in range(200): print('live',i,flush=True);time.sleep(0.05)"]);
        await Task.Delay(800); // window and PTY start-up is not part of the flood
        var watch = Stopwatch.StartNew();
        var probes = new List<(double Ms, long At)>();
        while (!t.Tail.Contains("READY") && watch.Elapsed < TimeSpan.FromSeconds(60))
        {
            var probe = Stopwatch.StartNew();
            await Task.Run(() => Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Input).GetTask());
            probes.Add((probe.Elapsed.TotalMilliseconds, watch.ElapsedMilliseconds));
            await Task.Delay(5);
        }

        Check("100k lines", watch.Elapsed < TimeSpan.FromSeconds(10), $"{watch.ElapsedMilliseconds} ms");
        var worst = probes.MaxBy(p => p.Ms);
        var sorted = probes.Select(p => p.Ms).Order().ToArray();
        Check("UI latency during flood < 50 ms", worst.Ms < 50,
            $"p50 {sorted[sorted.Length / 2]:0.0}, p99 {sorted[sorted.Length * 99 / 100]:0.0}, worst {worst.Ms:0.0} ms at {worst.At} ms; slowest feed {t.Pane.SlowestFeed.Time.TotalMilliseconds:0.0} ms for {t.Pane.SlowestFeed.Bytes} bytes");
        var model = t.Pane.Model;
        Check("scrollback kept", model.MaxScrollback >= 9_900, $"{model.MaxScrollback} lines");

        var center = new Point(t.Window.Width / 2, t.Window.Height / 2);
        for (var i = 0; i < 30; i++) t.Window.MouseWheel(center, new Vector(0, 2));
        await Task.Delay(50);
        var top = t.TopLine;
        await Task.Delay(1500);
        Check("view holds still while output arrives", t.TopLine == top && !model.IsCaretVisible, $"'{top}' -> '{t.TopLine}'");
        await t.Capture(Path.Combine(output, "scroll.png"));

        var frames = Stopwatch.StartNew();
        for (var i = 0; i < 100; i++) { t.Window.MouseWheel(center, new Vector(0, 2)); t.Window.CaptureRenderedFrame()?.Dispose(); }
        Check("scroll + full redraw < 16 ms", frames.Elapsed.TotalMilliseconds / 100 < 16, $"{frames.Elapsed.TotalMilliseconds / 100:0.0} ms/frame");
        model.Send("x");
        Check("typing returns to the bottom", model.IsCaretVisible);
    }

    private Task<Term> Record(string prelude)
    {
        var file = Path.Combine(output, $"rx-{Guid.NewGuid():N}.bin");
        return Open("/usr/bin/env", ["python3", "-I", s_recorder, file, prelude], file);
    }

    private static async Task<Term> Open(string file, string[] arguments, string? received = null)
    {
        var term = new Term(new TerminalPane(file, arguments, "/tmp"), received);
        if (received is not null) await term.WaitFor("READY");
        return term;
    }

    private static (int, int, int) Pixel(WriteableBitmap bitmap, double x, double y)
    {
        using var fb = bitmap.Lock();
        unsafe
        {
            var p = (byte*)fb.Address + (int)y * fb.RowBytes + (int)x * 4;
            return fb.Format == PixelFormats.Bgra8888 ? (p[2], p[1], p[0]) : (p[0], p[1], p[2]);
        }
    }
}

sealed class Term : IDisposable
{
    private readonly string? _file;
    private int _skip;

    public Term(TerminalPane pane, string? file)
    {
        Pane = pane;
        _file = file;
        Window = new Window { Width = 900, Height = 500, Content = pane };
        Window.Show();
        pane.Terminal.Focus();
    }

    public TerminalPane Pane { get; }
    public Window Window { get; }
    public byte[] Received => File.Exists(_file) ? File.ReadAllBytes(_file!)[_skip..] : [];
    public Size CellSize => new(Pane.Terminal.Bounds.Width / Pane.Model.Terminal.Cols, Pane.Terminal.Bounds.Height / Pane.Model.Terminal.Rows);
    public string Text { get { Pane.Model.SelectAll(); var s = Pane.Model.SelectedText; Pane.Model.ClearSelection(); return s; } }
    public string TopLine => Line(Pane.Model.Terminal.Buffer.YDisp);
    public string Tail { get { var b = Pane.Model.Terminal.Buffer; return string.Join("\n", Enumerable.Range(b.YBase, Pane.Model.Terminal.Rows).Select(Line)); } }

    private string Line(int row) => Pane.Model.Terminal.Buffer.Lines[row]?.TranslateToString(true) ?? "";
    public void Truncate() => _skip = (int)new FileInfo(_file!).Length;

    public void Key(Key key, RawInputModifiers modifiers, PhysicalKey physical, string? symbol, string? text = null)
    {
        Window.KeyPress(key, modifiers, physical, symbol);
        if (text is not null) Window.KeyTextInput(text);
        Window.KeyRelease(key, modifiers, physical, symbol);
    }

    public async Task Expect(string name, string hex, Action act, Checks checks)
    {
        Truncate();
        act();
        await WaitForBytes(hex.Length / 2, 1000);
        await Task.Delay(30);
        var got = Convert.ToHexString(Received);
        checks.Check(name, got == hex, got == hex ? "" : $"got '{got}', expected '{hex}'");
    }

    public async Task WaitForBytes(int count, int timeout = 15000)
    {
        var watch = Stopwatch.StartNew();
        while (Received.Length < count && watch.ElapsedMilliseconds < timeout) await Task.Delay(10);
    }

    public async Task WaitFor(string text)
    {
        var watch = Stopwatch.StartNew();
        while (!Text.Contains(text))
        {
            if (watch.ElapsedMilliseconds > 10000) throw new TimeoutException($"'{text}' never appeared. Screen: {Text}");
            await Task.Delay(20);
        }
    }

    public async Task<WriteableBitmap> Capture(string file)
    {
        await Task.Delay(100);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var frame = Window.CaptureRenderedFrame()!;
        frame.Save(file);
        return frame;
    }

    public void Dispose()
    {
        Pane.Session?.Dispose();
        Window.Close();
    }
}

/// <summary>Drives any program through the real control: one step per line (type, key, paste, wait, until, shot, size, wheel).</summary>
static class Drive
{
    public static async Task Run(string output, string steps, string directory, string command, string[] arguments)
    {
        using var t = new Term(new TerminalPane(command, arguments, directory), null);
        t.Window.Width = 1000;
        t.Window.Height = 640;
        using var raw = File.Create(Path.Combine(output, "drive.raw"));
        t.Pane.Fed += data => raw.Write(data.Span);
        foreach (var line in File.ReadAllLines(steps))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var (verb, rest) = line.Split(' ', 2) is [var v, var r] ? (v, r) : (line, "");
            switch (verb)
            {
                case "type": foreach (var c in rest) { t.Window.KeyTextInput(c.ToString()); await Task.Delay(15); } break;
                case "paste": await t.Window.Clipboard!.SetTextAsync(rest.Replace("\\n", "\n")); t.Key(Key.V, RawInputModifiers.Meta, PhysicalKey.V, "v"); break;
                case "wait": await Task.Delay(int.Parse(rest)); break;
                case "until":
                    var watch = Stopwatch.StartNew();
                    while (!t.Tail.Contains(rest) && watch.ElapsedMilliseconds < 45000) await Task.Delay(50);
                    Console.WriteLine($"until '{rest}': {(t.Tail.Contains(rest) ? "ok" : "TIMEOUT")} {watch.ElapsedMilliseconds} ms");
                    break;
                case "shot": (await t.Capture(Path.Combine(output, rest + ".png"))).Dispose(); break;
                case "size": var wh = rest.Split(' '); t.Window.Width = int.Parse(wh[0]); t.Window.Height = int.Parse(wh[1]); break;
                case "wheel": for (var i = 0; i < Math.Abs(int.Parse(rest)); i++) { t.Window.MouseWheel(new Point(300, 200), new Vector(0, Math.Sign(int.Parse(rest)))); } break;
                case "key":
                    var parts = rest.Split('+');
                    var mods = RawInputModifiers.None;
                    foreach (var m in parts[..^1]) mods |= Enum.Parse<RawInputModifiers>(m);
                    var physical = parts[^1] switch { "Back" => PhysicalKey.Backspace, "Up" => PhysicalKey.ArrowUp, "Down" => PhysicalKey.ArrowDown, var x => Enum.Parse<PhysicalKey>(x) };
                    var symbol = parts[^1].Length == 1 ? parts[^1].ToLowerInvariant() : parts[^1] == "Enter" ? "\r" : null;
                    t.Key(Enum.Parse<Key>(parts[^1]), mods, physical, symbol);
                    await Task.Delay(60);
                    break;
                default: throw new FormatException(line);
            }
        }

        var engine = t.Pane.Model.Terminal.Engine;
        var buffer = t.Pane.Model.Terminal.Buffer;
        File.WriteAllLines(Path.Combine(output, "drive.txt"), Enumerable.Range(0, buffer.YBase + engine.Rows).Select(i => buffer.Lines[i]?.TranslateToString(true) ?? ""));
        Console.WriteLine($"size {engine.Cols}x{engine.Rows}");
        Console.WriteLine($"kitty={engine.KittyKeyboardActive} mouse={t.Pane.Model.IsMouseModeActive} alt={t.Pane.Model.Terminal.IsAlternateBufferActive} title={t.Pane.Model.Title} scrollback={t.Pane.Model.MaxScrollback}");
    }
}
