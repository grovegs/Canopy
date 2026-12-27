using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Engines.Godot;

// The Godot the user installed. The editor is also the program that imports files and runs a game that was not exported.
internal static partial class GodotEditor
{
    private const string CommandName = "godot";
    private const string CSharpMark = "mono";
    private static readonly Version s_oldest = new(4, 6);

    public static Version Oldest => s_oldest;

    // Null when there is none.
    public static async Task<string?> FindAsync(bool usesCSharp, CancellationToken cancellationToken)
    {
        string[] folders = ["/Applications", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications")];

        return FindApplication(folders, usesCSharp) ?? LoginShell.Find(CommandName, await LoginShell.GetPathAsync(cancellationToken).ConfigureAwait(false));
    }

    // Default when it does not say.
    public static async Task<Version?> GetVersionAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var result = await CommandRunner.RunAsync(new ProcessStartInfo(path, ["--version"]), cancellationToken).ConfigureAwait(false);
            return Version.TryParse(VersionPattern().Match(result.Output).Value, out var version) ? version : null;
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    // Only the edition for C# runs C#, and it runs everything else too. The highest name is the newest version.
    internal static string? FindApplication(ReadOnlySpan<string> folders, bool usesCSharp)
    {
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            var application = Directory.EnumerateDirectories(folder, "Godot*.app")
                .Select(static application => Path.Combine(application, "Contents", "MacOS", "Godot"))
                .Where(path => File.Exists(path) && (!usesCSharp || path.Contains(CSharpMark, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(static path => path, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            if (application is not null)
            {
                return application;
            }
        }

        return null;
    }

    [GeneratedRegex(@"^\d+\.\d+", RegexOptions.Multiline)]
    private static partial Regex VersionPattern();
}
