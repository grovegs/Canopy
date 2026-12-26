using System.Runtime.InteropServices;

namespace TerminalSpike;

/// <summary>Posts real NSEvents to this app's own window, to exercise the native macOS key path.</summary>
internal static partial class MacSelfTest
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const ulong Option = 1UL << 19;

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial nint objc_getClass(string name);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial nint sel_registerName(string name);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] private static partial nint Send(nint self, nint sel);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] private static partial nint Send(nint self, nint sel, nint a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] private static partial void SendPost(nint self, nint sel, nint a, byte atStart);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] private static partial void SendActivate(nint self, nint sel, byte ignore);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)] private static partial nint SendString(nint self, nint sel, string a);
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    [LibraryImport(CoreGraphics)] private static partial nint CGEventCreateKeyboardEvent(nint source, ushort keyCode, byte down);
    [LibraryImport(CoreGraphics)] private static partial void CGEventSetFlags(nint e, ulong flags);

    public static async Task RunAsync(nint window, TerminalPane pane, string output)
    {
        var app = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
        SendActivate(app, sel_registerName("activateIgnoringOtherApps:"), 1);
        await Task.Delay(1500);
        pane.Terminal.Focus();
        var log = new List<string>();
        var received = new List<byte>();
        pane.Model.UserInput += (_, e) => received.AddRange(e.Data.ToArray());

        // Key codes are positions: 0=A 1=S 5=G 8=C 32=U 31=O 14=E 34=I on ABC/QWERTY.
        async Task Case(string name, string expected, params (ushort Code, ulong Flags, string Chars)[] keys)
        {
            received.Clear();
            foreach (var (code, flags, chars) in keys)
            {
                foreach (var down in new byte[] { 1, 0 })
                {
                    // CGEvent-backed, like hardware keys: AppKit keeps dead-key state only for these.
                    var cg = CGEventCreateKeyboardEvent(0, code, down);
                    CGEventSetFlags(cg, flags);
                    var e = Send(objc_getClass("NSEvent"), sel_registerName("eventWithCGEvent:"), cg);
                    Send(Send(window, sel_registerName("firstResponder")), sel_registerName(down == 1 ? "keyDown:" : "keyUp:"), e);
                    await Task.Delay(40);
                }
            }

            await Task.Delay(150);
            var got = System.Text.Encoding.UTF8.GetString(received.ToArray());
            log.Add($"{(got == expected ? "PASS" : "FAIL")} {name}: got '{got}', expected '{expected}'");
        }

        await Case("plain letters", "sa", (1, 0, "s"), (0, 0, "a"));
        await Case("Option+C", "ç", (8, Option, "ç"));
        await Case("dead key Option+U, U", "ü", (32, Option, ""), (32, 0, "u"));
        await Case("dead key Option+U, O", "ö", (32, Option, ""), (31, 0, "o"));
        await Case("dead key Option+I, A", "â", (34, Option, ""), (0, 0, "a"));
        await Case("letters after a dead key", "as", (0, 0, "a"), (1, 0, "s"));
        await Case("Return", "\r", (36, 0, "\r"));
        await File.WriteAllLinesAsync(output, log);
    }
}
