using System.Text.Json;

namespace GroveGames.Canopy.App.Workspaces;

// How game and chat share the screen. It is the same in every tab, so nothing moves when the user switches.
internal sealed class PaneLayout
{
    private const double DefaultGameShare = 0.6;

    private readonly string _path;
    private readonly bool _isTouch;
    private double _gameShare;
    private PaneMode _mode;

    // The part of the width that the game has, from 0 to 1.
    public double GameShare => _gameShare;
    public PaneMode Mode => _mode;

    // A finger needs more room than a pointer, and the keyboard takes half of the screen.
    public bool IsTouch => _isTouch;

    public event Action? ModeChanged;

    // Where there is no room for both, the chat leads to its game and back to the list.
    public event Action? GameRequested;
    public event Action? BackRequested;

    public PaneLayout(string dataDirectory, bool isTouch = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);

        _path = Path.Combine(dataDirectory, "layout.json");
        _isTouch = isTouch;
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
