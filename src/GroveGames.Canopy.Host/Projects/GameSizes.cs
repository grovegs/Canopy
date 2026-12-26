using System.Collections.Immutable;
using System.Text.Json;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Projects;

// The sizes the user can choose from in every project, and the one each project has.
public sealed class GameSizes
{
    private const int MaxCount = 32;
    private static readonly ImmutableArray<GameSize> s_first = [new GameSize(1080, 1920), new GameSize(1920, 1080)];

    private readonly string _path;
    private ImmutableArray<GameSize> _all;
    private ImmutableDictionary<string, GameSize> _chosen;

    public ImmutableArray<GameSize> All => _all;

    public GameSizes(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);

        _path = Path.Combine(dataDirectory, "sizes.json");
        var saved = Load();
        _all = [.. saved.Sizes.Where(static size => size.IsValid).Distinct().Take(MaxCount)];
        _chosen = saved.Chosen.Where(static pair => pair.Value.IsValid).ToImmutableDictionary();
    }

    // Returns false when the list has it already or is full.
    public bool Add(GameSize size)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(size.IsValid, false, nameof(size));

        if (_all.Contains(size) || _all.Length >= MaxCount)
        {
            return false;
        }

        _all = _all.Add(size);
        Save();
        return true;
    }

    // Projects that have it go back to no size of their own.
    public bool Remove(GameSize size)
    {
        if (!_all.Contains(size))
        {
            return false;
        }

        _all = _all.Remove(size);
        _chosen = _chosen.RemoveRange(_chosen.Where(pair => pair.Value == size).Select(static pair => pair.Key));
        Save();
        return true;
    }

    public GameSize GetChosen(string projectKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectKey);

        return _chosen.GetValueOrDefault(projectKey);
    }

    public void Choose(string projectKey, GameSize size)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectKey);

        if (GetChosen(projectKey) == size)
        {
            return;
        }

        _chosen = size.IsEmpty ? _chosen.Remove(projectKey) : _chosen.SetItem(projectKey, size);
        Save();
    }

    private SavedGameSizes Load()
    {
        try
        {
            if (JsonSerializer.Deserialize(File.ReadAllBytes(_path), SavedGameSizesContext.Default.SavedGameSizes) is { } saved)
            {
                return saved;
            }
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            // Nothing was saved yet.
        }

        return new SavedGameSizes(s_first, null);
    }

    private void Save()
    {
        var temporary = _path + ".new";

        using (var stream = PrivateFiles.Open(temporary, FileMode.Create))
        {
            JsonSerializer.Serialize(stream, new SavedGameSizes(_all, _chosen), SavedGameSizesContext.Default.SavedGameSizes);
        }

        File.Move(temporary, _path, overwrite: true);
    }
}
