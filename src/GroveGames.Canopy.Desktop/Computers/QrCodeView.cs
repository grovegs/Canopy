using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace GroveGames.Canopy.Desktop.Computers;

// Black on white with a border, because cameras look for that.
internal sealed class QrCodeView : Control
{
    private const int QuietZone = 4;

    private QrCode? _code;

    public void Show(string text)
    {
        _code = new QrCode(text);
        InvalidateMeasure();
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (_code is not { } code)
        {
            return;
        }

        var module = GetModule(code);
        context.FillRectangle(Brushes.White, new Rect(Bounds.Size));

        for (var y = 0; y < code.Size; y++)
        {
            for (var x = 0; x < code.Size; x++)
            {
                if (code[x, y])
                {
                    context.FillRectangle(Brushes.Black, new Rect((x + QuietZone) * module, (y + QuietZone) * module, module, module));
                }
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        return _code is { } code ? new Size(1, 1) * (GetModule(code) * (code.Size + (2 * QuietZone))) : default;
    }

    // Whole pixels leave no lines between the squares.
    private static double GetModule(QrCode code)
    {
        return Math.Max(3, 240 / (code.Size + (2 * QuietZone)));
    }
}
