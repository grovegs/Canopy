using System.Text.Json;

namespace GroveGames.Canopy.Host.Projects;

public sealed class OpenTabsFile
{
    private readonly string _path;

    public OpenTabsFile(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);

        _path = Path.Combine(dataDirectory, "tabs.json");
    }

    public OpenTabs Load()
    {
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllBytes(_path), OpenTabsContext.Default.OpenTabs) ?? OpenTabs.Empty;
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            return OpenTabs.Empty;
        }
    }

    public void Save(OpenTabs tabs)
    {
        ArgumentNullException.ThrowIfNull(tabs);

        var temporary = _path + ".new";

        using (var stream = PrivateFiles.Open(temporary, FileMode.Create))
        {
            JsonSerializer.Serialize(stream, tabs, OpenTabsContext.Default.OpenTabs);
        }

        File.Move(temporary, _path, overwrite: true);
    }
}
