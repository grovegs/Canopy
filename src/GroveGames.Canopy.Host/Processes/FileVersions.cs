using System.Globalization;
using System.Text;

namespace GroveGames.Canopy.Host.Processes;

internal static class FileVersions
{
    public static string Read(params ReadOnlySpan<string> paths)
    {
        var version = new StringBuilder();

        foreach (var path in paths)
        {
            var file = new FileInfo(path);

            if (file.Exists)
            {
                version.Append(CultureInfo.InvariantCulture, $"{file.Length} {file.LastWriteTimeUtc.Ticks};");
            }
        }

        return version.ToString();
    }
}
