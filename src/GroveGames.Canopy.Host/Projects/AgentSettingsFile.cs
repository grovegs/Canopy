using System.Collections.Immutable;
using System.Text.Json;
using GroveGames.Canopy.Host.Agents;

namespace GroveGames.Canopy.Host.Projects;

// What the user chose for the agent of one project.
internal static class AgentSettingsFile
{
    public static ImmutableArray<AgentSetting> Load(string path)
    {
        try
        {
            var settings = JsonSerializer.Deserialize(File.ReadAllBytes(path), AgentSettingsContext.Default.ImmutableArrayAgentSetting);
            return settings.IsDefault ? [] : settings;
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            // Nothing was chosen yet.
            return [];
        }
    }

    public static void Save(string path, ImmutableArray<AgentSetting> settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(settings, AgentSettingsContext.Default.ImmutableArrayAgentSetting));
    }
}
