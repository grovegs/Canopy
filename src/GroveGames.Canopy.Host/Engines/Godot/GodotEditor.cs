using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Engines.Godot;

internal static partial class GodotEditor
{
    private const string CommandName = "godot";
    private const string CSharpMark = "mono";
    private static readonly Version s_oldest = new(4, 6);

    public static Version Oldest => s_oldest;

    public static string GetInstallText(bool usesCSharp)
    {
        var name = usesCSharp ? "the .NET edition of Godot" : "Godot";
        var how = OperatingSystem.IsMacOS() ? $"Install {name} in the Applications folder" : $"Install {name} and open the project in it once, so that Canopy knows where it is";
        return (usesCSharp ? "This project uses C#. " : string.Empty) + how + ", then try again.";
    }

    public static async Task<string?> FindAsync(string directory, bool usesCSharp, CancellationToken cancellationToken)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        if (OperatingSystem.IsMacOS())
        {
            return FindApplication(["/Applications", Path.Combine(home, "Applications")], usesCSharp) ?? await FindCommandAsync(cancellationToken).ConfigureAwait(false);
        }

        return FindLastUsed(directory)
            ?? (usesCSharp ? null : await FindCommandAsync(cancellationToken).ConfigureAwait(false))
            ?? FindProgram(GetFolders(home), usesCSharp)
            ?? await FindCommandAsync(cancellationToken).ConfigureAwait(false);
    }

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

    internal static string? FindLastUsed(string directory)
    {
        try
        {
            var path = PathPattern().Match(File.ReadAllText(Path.Combine(directory, ".godot", "editor", "project_metadata.cfg"))).Groups[1].Value;
            return Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith("//", StringComparison.Ordinal) && File.Exists(path) && Path.GetFileName(path).StartsWith(CommandName, StringComparison.OrdinalIgnoreCase)
                && !Path.GetFullPath(path).StartsWith(Path.GetFullPath(directory), StringComparison.OrdinalIgnoreCase) ? path : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static string? FindProgram(ReadOnlySpan<string> folders, bool usesCSharp)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };

        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            var program = Directory.EnumerateFiles(folder, "godot*", options)
                .Where(path => ProgramPattern().IsMatch(Path.GetFileName(path)) && (!usesCSharp || path.Contains(CSharpMark, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(static path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            if (program is not null)
            {
                return program;
            }
        }

        return null;
    }

    private static string[] GetFolders(string home)
    {
        string[] shared = [Path.Combine(home, "Downloads"), Path.Combine(home, "Desktop"), Path.Combine(home, "Applications"), Path.Combine(home, "Godot")];
        return OperatingSystem.IsWindows()
            ? [
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages"),
                .. shared,
            ]
            : ["/opt", Path.Combine(home, ".local", "bin"), .. shared];
    }

    private static async Task<string?> FindCommandAsync(CancellationToken cancellationToken)
    {
        return LoginShell.Find(CommandName, await LoginShell.GetPathAsync(cancellationToken).ConfigureAwait(false));
    }

    [GeneratedRegex("""^executable_path\s*=\s*"([^"]*)"\s*$""", RegexOptions.Multiline)]
    private static partial Regex PathPattern();

    [GeneratedRegex(@"^godot(?!.*console).*(win64|windows_arm64|x86_64|arm64)(\.exe)?$", RegexOptions.IgnoreCase)]
    private static partial Regex ProgramPattern();

    [GeneratedRegex(@"^\d+\.\d+", RegexOptions.Multiline)]
    private static partial Regex VersionPattern();
}
