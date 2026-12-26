using Avalonia;
using Avalonia.Input.TextInput;
using SvcSystems.UI.Terminal;

namespace GroveGames.Canopy.Desktop.Terminals;

internal sealed class TerminalInputMethodClient : TextInputMethodClient
{
    private readonly TerminalControl _control;
    private readonly TerminalControlModel _model;

    public override Visual TextViewVisual => _control;
    public override bool SupportsPreedit => false;
    public override bool SupportsSurroundingText => false;
    public override string SurroundingText => string.Empty;

    public override TextSelection Selection
    {
        get => default;
        set { }
    }

    public override Rect CursorRectangle
    {
        get
        {
            var width = _control.Bounds.Width / _model.Terminal.Cols;
            var height = _control.Bounds.Height / _model.Terminal.Rows;
            return new Rect(_model.CaretColumn * width, _model.CaretRow * height, width, height);
        }
    }

    public TerminalInputMethodClient(TerminalControl control, TerminalControlModel model)
    {
        _control = control;
        _model = model;
    }

    public void NotifyCursorMoved()
    {
        RaiseCursorRectangleChanged();
    }
}
