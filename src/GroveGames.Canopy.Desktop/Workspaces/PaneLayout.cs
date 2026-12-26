using System.Text.Json;

namespace GroveGames.Canopy.Desktop.Workspaces;

// Where the user put the border between game and chat. It is the same in every tab, so nothing moves when they switch.
internal sealed class PaneLayout
{
    private const double DefaultGameShare = 0.6;

    private readonly string _path;
    private double _gameShare;

    // The part of the width that the game has, from 0 to 1.
    public double GameShare => _gameShare;

    public PaneLayout(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);

        _path = Path.Combine(dataDirectory, "layout.json");
        _gameShare = Load();
    }

    public void SetGameShare(double share)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(share);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(share, 1);

        _gameShare = share;
        File.WriteAllBytes(_path, JsonSerializer.SerializeToUtf8Bytes(new SavedPaneLayout(share), PaneLayoutContext.Default.SavedPaneLayout));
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
