using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using TerminalSpike;

namespace GameViewSpike;

/// <summary>Automated acceptance run: frame rate, tap latency, Unity overhead, and video under terminal load.</summary>
internal sealed partial class Probe(Window window, GameView view, GameLink link, TerminalPane pane, string output)
{
    private readonly StreamWriter _log = new(Path.Combine(output, "probe.txt")) { AutoFlush = true };

    public async Task RunAsync()
    {
        var watch = Stopwatch.StartNew();
        while (view.SurfaceSize.Width == 0)
        {
            if (watch.Elapsed.TotalSeconds > 45)
            {
                _log.WriteLine($"FAIL no frames: {view.Info}");
                return;
            }

            await Task.Delay(100);
        }

        await Task.Delay(2000);
        _log.WriteLine($"surface {view.SurfaceSize}");
        if (Environment.GetEnvironmentVariable("CANOPY_PROBE") == "click")
        {
            await Click(0.5, 1 - 115 / 1080.0);
            await Click(0.5, 115 / 1080.0);
            await Task.Delay(300);
            Capture("click.png");
            _log.WriteLine("clicks done");
            return;
        }

        await FrameRate("idle terminal", 8);
        await Latency();
        await Click(0.5, 1 - 115 / 1080.0); // the button's center
        await Click(0.5, 115 / 1080.0);     // its mirror image, where a flipped mapping would hit it
        await Task.Delay(300);
        Capture("window.png");              // must read "Button 1"
        pane.Model.Send("for i in $(seq 1 400000); do echo \"line $i some output while the game runs\"; done; clear\r");
        await Task.Delay(500);
        await FrameRate("terminal flood", 6);
        pane.Model.Send([0x03]);
        await Task.Delay(500);

        File.Delete("/tmp/canopy-bench.txt");
        link.StartBenchmark();
        while (!File.Exists("/tmp/canopy-bench.txt") && watch.Elapsed.TotalSeconds < 150)
        {
            await Task.Delay(250);
        }

        await Task.Delay(100);
        _log.WriteLine("Unity frame time, stream off/on: " + (File.Exists("/tmp/canopy-bench.txt") ? await File.ReadAllTextAsync("/tmp/canopy-bench.txt") : "TIMEOUT"));
    }

    private async Task FrameRate(string name, int seconds)
    {
        var times = new List<long>();
        void Shown(ulong _, long at) => times.Add(at);
        view.FrameShown += Shown;
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        view.FrameShown -= Shown;
        var gaps = new List<double>();
        for (var i = 1; i < times.Count; i++)
        {
            gaps.Add(Stopwatch.GetElapsedTime(times[i - 1], times[i]).TotalMilliseconds);
        }

        gaps.Sort();
        _log.WriteLine(gaps.Count == 0
            ? $"{name}: no frames"
            : $"{name}: {gaps.Count / (gaps.Sum() / 1000):0.0} FPS shown, gap p50 {gaps[gaps.Count / 2]:0.0} p99 {gaps[gaps.Count * 99 / 100]:0.0} max {gaps[^1]:0.0} ms");
    }

    // The game flips a corner patch on each press; the time runs from sending the press to that frame.
    private async Task Latency()
    {
        long pressed = 0, received = 0, shown = 0;
        byte before = 0;
        const int X = 32, Y = 32;
        nint latest = 0;
        void Received(nint surface, long at)
        {
            latest = surface;
            if (Volatile.Read(ref pressed) != 0 && received == 0 && Math.Abs(Mac.ReadGreen(surface, X, Y) - before) > 100)
            {
                received = at;
            }
        }

        void Shown(ulong _, long at)
        {
            if (received != 0 && shown == 0)
            {
                shown = at;
            }
        }

        view.FrameReceived += Received;
        view.FrameShown += Shown;
        await Task.Delay(100);
        await Task.Delay(100);

        var toFrame = new List<double>();
        var toShown = new List<double>();
        var missed = 0;
        for (var i = 0; i < 60; i++)
        {
            (received, shown) = (0, 0);
            before = Mac.ReadGreen(latest, X, Y);
            var start = Stopwatch.GetTimestamp();
            Volatile.Write(ref pressed, start);
            link.SendPointer(1, 0.5, 0.5);
            for (var wait = 0; wait < 100 && shown == 0; wait++)
            {
                await Task.Delay(5);
            }

            Volatile.Write(ref pressed, 0);
            link.SendPointer(2, 0.5, 0.5);
            if (shown == 0)
            {
                missed++;
            }
            else
            {
                toFrame.Add(Stopwatch.GetElapsedTime(start, received).TotalMilliseconds);
                toShown.Add(Stopwatch.GetElapsedTime(start, shown).TotalMilliseconds);
            }

            await Task.Delay(60 + i * 7 % 40);
        }

        view.FrameReceived -= Received;
        view.FrameShown -= Shown;
        _log.WriteLine($"press → changed frame received: {Describe(toFrame)}");
        _log.WriteLine($"press → changed frame composited: {Describe(toShown)}, missed {missed}");
    }

    private static string Describe(List<double> values)
    {
        if (values.Count == 0)
        {
            return "no samples";
        }

        values.Sort();
        return $"p50 {values[values.Count / 2]:0.0} p95 {values[values.Count * 95 / 100]:0.0} max {values[^1]:0.0} ms (n={values.Count})";
    }

    // A real NSEvent to our own window, so the whole path is covered: AppKit, Avalonia hit test, mapping, Unity, uGUI.
    private async Task Click(double x, double y)
    {
        var picture = view.PictureBounds;
        var point = view.TranslatePoint(new Point(picture.X + x * picture.Width, picture.Y + y * picture.Height), window)!.Value;
        var handle = window.TryGetPlatformHandle()!.Handle;
        var number = SendWindowNumber(handle, sel_registerName("windowNumber"));
        foreach (var type in new ulong[] { 5, 1, 2 }) // moved, down, up
        {
            var e = SendMouseEvent(objc_getClass("NSEvent"),
                sel_registerName("mouseEventWithType:location:modifierFlags:timestamp:windowNumber:context:eventNumber:clickCount:pressure:"),
                type, point.X, window.ClientSize.Height - point.Y, 0, Environment.TickCount64 / 1000.0, number, 0, 0, 1, 1);
            SendEvent(handle, sel_registerName("sendEvent:"), e);
            await Task.Delay(100);
        }
    }

    // Our own window only, so no screen recording permission is involved.
    private void Capture(string file)
    {
        var id = (uint)SendWindowNumber(window.TryGetPlatformHandle()!.Handle, sel_registerName("windowNumber"));
        var image = CGWindowListCreateImage(double.PositiveInfinity, double.PositiveInfinity, 0, 0, 1 << 3, id, 1);
        _log.WriteLine(image == 0 ? "capture failed" : $"captured {Save(image, Path.Combine(output, file))}");
    }

    private static bool Save(nint image, string path)
    {
        var url = CFURLCreateFromFileSystemRepresentation(0, path, path.Length, 0);
        var destination = CGImageDestinationCreateWithURL(url, CFStringCreateWithCString(0, "public.png", 0x08000100), 1, 0);
        CGImageDestinationAddImage(destination, image, 0);
        return CGImageDestinationFinalize(destination);
    }

    private const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string IO = "/System/Library/Frameworks/ImageIO.framework/ImageIO";
    [LibraryImport("/usr/lib/libobjc.A.dylib", StringMarshalling = StringMarshalling.Utf8)] private static partial nint sel_registerName(string name);
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static partial nint SendWindowNumber(nint self, nint sel);
    [LibraryImport("/usr/lib/libobjc.A.dylib", StringMarshalling = StringMarshalling.Utf8)] private static partial nint objc_getClass(string name);
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static partial void SendEvent(nint self, nint sel, nint e);
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial nint SendMouseEvent(nint self, nint sel, ulong type, double x, double y, ulong flags, double time,
        nint window, nint context, nint number, nint clicks, float pressure);
    [LibraryImport(CG)] private static partial nint CGWindowListCreateImage(double x, double y, double w, double h, uint options, uint window, uint imageOptions);
    [LibraryImport(CF, StringMarshalling = StringMarshalling.Utf8)] private static partial nint CFURLCreateFromFileSystemRepresentation(nint allocator, string path, nint length, byte directory);
    [LibraryImport(CF, StringMarshalling = StringMarshalling.Utf8)] private static partial nint CFStringCreateWithCString(nint allocator, string text, uint encoding);
    [LibraryImport(IO)] private static partial nint CGImageDestinationCreateWithURL(nint url, nint type, nuint count, nint options);
    [LibraryImport(IO)] private static partial void CGImageDestinationAddImage(nint destination, nint image, nint properties);
    [LibraryImport(IO)] [return: MarshalAs(UnmanagedType.I1)] private static partial bool CGImageDestinationFinalize(nint destination);
}
