using System.Text.Json.Serialization;

namespace GroveGames.Canopy.App.Workspaces;

internal sealed class SavedPaneLayout
{
    private readonly double _gameShare;

    public double GameShare => _gameShare;

    [JsonConstructor]
    public SavedPaneLayout(double gameShare)
    {
        _gameShare = gameShare;
    }
}
