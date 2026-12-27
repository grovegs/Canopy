using System.Text.RegularExpressions;

namespace GroveGames.Canopy.Host.Engines.Godot;

// What project.godot says about the game.
internal sealed partial class GodotProject
{
    public const string FileName = "project.godot";

    private const string Root = "res://";

    private readonly string _directory;
    private readonly bool _usesCSharp;
    private readonly string _assembly;
    private readonly string? _icon;

    public string Directory => _directory;
    public bool UsesCSharp => _usesCSharp;

    // The C# project the game is built from. A solution next to it makes the name necessary.
    public string BuildPath => Path.Combine(_directory, _assembly + ".csproj");

    // The file of the icon the user chose, or null.
    public string? Icon => _icon;

    public GodotProject(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        _directory = directory;
        var text = ReadText(Path.Combine(directory, FileName));
        _usesCSharp = FeaturesPattern().Match(text).Value.Contains("\"C#\"", StringComparison.Ordinal);
        _assembly = AssemblyPattern().Match(text) is { Success: true } assembly ? assembly.Groups[1].Value : NamePattern().Match(text).Groups[1].Value;
        _icon = FindIcon(IconPattern().Match(text).Groups[1].Value);
    }

    public static bool Exists(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        return File.Exists(Path.Combine(directory, FileName));
    }

    // Whether the game must run again after a change of this file. Godot and the C# build write the rest themselves.
    public static bool IsSource(string relativePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(relativePath);

        var path = '/' + relativePath.Replace(Path.DirectorySeparatorChar, '/');
        return !path.Contains("/.", StringComparison.Ordinal) && !path.Contains("/obj/", StringComparison.Ordinal)
            && Path.GetExtension(path) is not (".import" or ".uid" or ".tmp" or ".md");
    }

    // Godot also refers to files by a number that only its cache can resolve. The icon it creates has this name.
    private string? FindIcon(string value)
    {
        var name = value.StartsWith(Root, StringComparison.Ordinal) ? value[Root.Length..] : "icon.png";
        var path = Path.GetFullPath(Path.Combine(_directory, name));
        return path.StartsWith(_directory + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            && Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" && File.Exists(path) ? path : null;
    }

    private static string ReadText(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    [GeneratedRegex("""^config/features\s*=.*$""", RegexOptions.Multiline)]
    private static partial Regex FeaturesPattern();

    [GeneratedRegex("""^config/icon\s*=\s*"([^"]*)"\s*$""", RegexOptions.Multiline)]
    private static partial Regex IconPattern();

    [GeneratedRegex("""^project/assembly_name\s*=\s*"([^"]*)"\s*$""", RegexOptions.Multiline)]
    private static partial Regex AssemblyPattern();

    [GeneratedRegex("""^config/name\s*=\s*"([^"]*)"\s*$""", RegexOptions.Multiline)]
    private static partial Regex NamePattern();
}
