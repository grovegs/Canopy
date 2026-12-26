using Avalonia;
using Avalonia.Input.TextInput;
using SvcSystems.UI.Terminal;

namespace TerminalSpike;

/// <summary>
/// SvcSystems.UI.Terminal 2.3.8 offers no input method client, and Avalonia then never consults the macOS
/// input system, so dead keys (Option+U, U → ü) and IMEs are lost. Offering one from the host is enough.
/// </summary>
internal sealed class TerminalInputClient(TerminalControl terminal) : TextInputMethodClient
{
    public override Visual TextViewVisual => terminal;

    public override bool SupportsPreedit => false;

    public override bool SupportsSurroundingText => false;

    public override string SurroundingText => string.Empty;

    public override TextSelection Selection { get; set; }

    public override Rect CursorRectangle
    {
        get
        {
            var model = terminal.Model!;
            var width = terminal.Bounds.Width / model.Terminal.Cols;
            var height = terminal.Bounds.Height / model.Terminal.Rows;
            return new Rect(model.CaretColumn * width, model.CaretRow * height, width, height);
        }
    }

    public void MoveCursor() => RaiseCursorRectangleChanged();
}
