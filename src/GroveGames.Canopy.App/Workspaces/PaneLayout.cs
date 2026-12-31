using System.Text.Json;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Workspaces;

internal sealed class PaneLayout
{
    public const double BarHeight = 56;
    public const double TouchButtonSize = 40;
    public const double TouchEdge = 12;

    private const double DefaultGameShare = 0.6;

    private readonly string _path;
    private readonly bool _isTouch;
    private readonly Func<IWorkspace, Action, bool>? _allowSending;
    private double _gameShare;
    private PaneMode _mode;

    public double GameShare => _gameShare;
    public PaneMode Mode => _mode;

    public bool IsTouch => _isTouch;

    public event Action? ModeChanged;

    public event Action? GameRequested;
    public event Action? BackRequested;

    public PaneLayout(string dataDirectory, bool isTouch = false, Func<IWorkspace, Action, bool>? allowSending = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);

        _path = Path.Combine(dataDirectory, "layout.json");
        _isTouch = isTouch;
        _allowSending = allowSending;
        _gameShare = Load();
    }

    public void SetGameShare(double share)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(share);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(share, 1);

        _gameShare = share;
        File.WriteAllBytes(_path, JsonSerializer.SerializeToUtf8Bytes(new SavedPaneLayout(share), PaneLayoutContext.Default.SavedPaneLayout));
    }

    public void SetMode(PaneMode mode)
    {
        if (_mode == mode)
        {
            return;
        }

        _mode = mode;
        ModeChanged?.Invoke();
    }

    public bool AllowSending(IWorkspace workspace, Action allowed)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(allowed);

        return _allowSending is null || _allowSending(workspace, allowed);
    }

    public void RequestGame()
    {
        GameRequested?.Invoke();
    }

    public void RequestBack()
    {
        BackRequested?.Invoke();
    }

    private double Load()
    {
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllBytes(_path), PaneLayoutContext.Default.SavedPaneLayout) is { GameShare: > 0 and < 1 } saved ? saved.GameShare : DefaultGameShare;
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            return DefaultGameShare;
        }
    }
}
