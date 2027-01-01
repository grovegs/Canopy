using System.Collections.Immutable;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Projects;

public sealed class ProjectTabs
{
    private readonly string _path;
    private ImmutableArray<ProjectTab> _all;

    public ImmutableArray<ProjectTab> All => _all;

    public ProjectTabs(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);

        _path = Path.Combine(dataDirectory, "branches.json");
        _all = Load();
    }

    public ProjectTab? Find(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        return _all.FirstOrDefault(tab => tab.Id == id);
    }

    public ProjectTab? FindByDirectory(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return _all.FirstOrDefault(tab => tab.Directory == directory);
    }

    public void Set(ProjectTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);

        _all = [.. _all.Where(known => known.Id != tab.Id), tab];
        Save();
    }

    public void Remove(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        _all = [.. _all.Where(tab => tab.Id != id)];
        Save();
    }

    private ImmutableArray<ProjectTab> Load()
    {
        try
        {
            var tabs = JsonSerializer.Deserialize(File.ReadAllBytes(_path), ProjectTabsContext.Default.ImmutableArrayProjectTab);
            return tabs.IsDefault ? [] : tabs;
        }
        catch (IOException)
        {
            return [];
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            File.Move(_path, _path + ".damaged", overwrite: true);
            return [];
        }
    }

    private void Save()
    {
        var temporary = _path + ".new";

        using (var stream = PrivateFiles.Open(temporary, FileMode.Create))
        {
            JsonSerializer.Serialize(stream, _all, ProjectTabsContext.Default.ImmutableArrayProjectTab);
        }

        File.Move(temporary, _path, overwrite: true);
    }
}
