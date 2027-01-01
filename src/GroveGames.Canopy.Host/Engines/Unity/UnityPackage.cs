using System.Reflection;
using System.Text;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Engines.Unity;

internal static class UnityPackage
{
    public const string Name = "com.grovegames.canopy";

    private const string Repository = "https://github.com/grovegs/Canopy.git";
    private const string Folder = "src/GroveGames.Canopy.Unity/Packages/" + Name;
    private const string LocalVersion = "0.0.0";

    public static string FindAddress()
    {
        var version = typeof(UnityPackage).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? LocalVersion;
        return GetAddress(version);
    }

    public static string GetAddress(string version)
    {
        ArgumentException.ThrowIfNullOrEmpty(version);

        var release = version.Split('+')[0];
        return release.Split('-')[0] == LocalVersion ? $"{Repository}?path={Folder}" : $"{Repository}#upm/v{release}";
    }

    public static bool IsIn(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        if (Directory.Exists(Path.Combine(directory, "Packages", Name)))
        {
            return true;
        }

        try
        {
            var manifest = File.ReadAllBytes(GetManifestPath(directory));
            using var document = JsonDocument.Parse(manifest.AsMemory(GetStart(manifest)));
            return document.RootElement.TryGetProperty("dependencies"u8, out var dependencies) && dependencies.TryGetProperty(Name, out _);
        }
        catch (Exception exception) when (exception is IOException or JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    public static bool TryAdd(string directory, string address)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(address);

        try
        {
            var path = GetManifestPath(directory);

            if (AddTo(File.ReadAllBytes(path), address) is not { } manifest)
            {
                return false;
            }

            File.WriteAllBytes(path, manifest);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static byte[]? AddTo(byte[] manifest, string address)
    {
        var start = GetStart(manifest);

        try
        {
            if (FindDependencies(manifest.AsSpan(start)) is not { } position)
            {
                return null;
            }

            position += start;
            var rest = manifest.AsSpan(position);
            var space = rest[..rest.IndexOfAnyExcept(" \t\r\n"u8)];
            var isEmpty = rest[space.Length] == '}';
            var newLine = manifest.AsSpan().IndexOf("\r\n"u8) >= 0 ? "\r\n" : "\n";
            var before = isEmpty ? $"{newLine}    " : Encoding.UTF8.GetString(space);
            var after = !isEmpty ? "," : space.IsEmpty ? $"{newLine}  " : string.Empty;
            var line = Encoding.UTF8.GetBytes($"{before}\"{Name}\": \"{address}\"{after}");
            return [.. manifest.AsSpan(0, position), .. line, .. rest];
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static int? FindDependencies(ReadOnlySpan<byte> manifest)
    {
        var reader = new Utf8JsonReader(manifest);
        int? position = null;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == 1 && reader.ValueTextEquals("dependencies"u8))
            {
                reader.Read();
                position = reader.TokenType == JsonTokenType.StartObject ? (int)reader.BytesConsumed : null;
            }
        }

        return position;
    }

    private static int GetStart(byte[] manifest)
    {
        return manifest.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
    }

    private static string GetManifestPath(string directory)
    {
        return Path.Combine(directory, "Packages", "manifest.json");
    }
}
