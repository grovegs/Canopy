using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Html;

internal static class HtmlSaves
{
    private static readonly string[] s_folders = ["Local Storage", "IndexedDB"];

    public static void Bring(string source, string target)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentException.ThrowIfNullOrEmpty(target);

        if (Directory.Exists(target) || !Directory.Exists(source))
        {
            return;
        }

        var unfinished = target + ".new";

        if (Directory.Exists(unfinished))
        {
            Directory.Delete(unfinished, recursive: true);
        }

        PrivateFiles.CreateDirectory(unfinished);

        foreach (var folder in s_folders)
        {
            if (Directory.Exists(Path.Combine(source, folder)))
            {
                Copy(Path.Combine(source, folder), Path.Combine(unfinished, folder));
            }
        }

        Directory.Move(unfinished, target);
    }

    private static void Copy(string source, string target)
    {
        PrivateFiles.CreateDirectory(target);

        foreach (var file in Directory.EnumerateFiles(source))
        {
            if (Path.GetFileName(file) != "LOCK")
            {
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
            }
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            Copy(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }
}
