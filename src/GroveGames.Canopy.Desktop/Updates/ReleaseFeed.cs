using System.Text.Json;

namespace GroveGames.Canopy.Desktop.Updates;

// Reads the releases on GitHub. Canopy only sees its own kind: Canopy Dev the development versions, Canopy the others.
internal static class ReleaseFeed
{
    private const string HashPrefix = "sha256:";

    public static Uri Address { get; } = new Uri("https://api.github.com/repos/grovegs/Canopy/releases?per_page=30");

    public static Release? FindNewest(JsonElement releases, AppVersion current, string fileEnding)
    {
        ArgumentNullException.ThrowIfNull(fileEnding);

        Release? newest = null;

        foreach (var release in releases.EnumerateArray())
        {
            var tag = release.GetProperty("tag_name").GetString() ?? string.Empty;

            if (release.GetProperty("draft").GetBoolean() || !AppVersion.TryParse(tag.TrimStart('v'), out var version) || version.IsDevelopment != current.IsDevelopment || !version.IsNewerThan(newest?.Version ?? current))
            {
                continue;
            }

            var (file, hash) = FindFile(release.GetProperty("assets"), fileEnding);
            newest = new Release(version, new Uri(release.GetProperty("html_url").GetString()!), file, hash);
        }

        return newest;
    }

    private static (Uri? File, string Hash) FindFile(JsonElement assets, string fileEnding)
    {
        foreach (var asset in assets.EnumerateArray())
        {
            if (fileEnding.Length > 0 && asset.GetProperty("name").GetString()?.EndsWith(fileEnding, StringComparison.Ordinal) == true && asset.TryGetProperty("digest", out var digest) && digest.GetString() is { } hash && hash.StartsWith(HashPrefix, StringComparison.Ordinal))
            {
                return (new Uri(asset.GetProperty("browser_download_url").GetString()!), hash[HashPrefix.Length..]);
            }
        }

        return (null, string.Empty);
    }
}
