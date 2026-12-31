using Avalonia.Controls;

namespace GroveGames.Canopy.App.Mobile;

internal readonly struct MobilePage
{
    private readonly Control _view;
    private readonly int _depth;
    private readonly bool _hasBar;

    public Control View => _view;
    public int Depth => _depth;
    public bool HasBar => _hasBar;

    public MobilePage(Control view, int depth, bool hasBar)
    {
        ArgumentNullException.ThrowIfNull(view);

        _view = view;
        _depth = depth;
        _hasBar = hasBar;
    }
}
