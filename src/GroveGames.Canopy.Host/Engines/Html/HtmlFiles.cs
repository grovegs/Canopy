namespace GroveGames.Canopy.Host.Engines.Html;

// Finds a game's page, and the files the page asks for.
internal static class HtmlFiles
{
    private const string PageName = "index.html";

    // In a Unity project the page is what the app shows in its web view.
    public static string? FindPage(string directory)
    {
        var page = Path.Combine(directory, PageName);

        if (File.Exists(page))
        {
            return page;
        }

        var assets = Path.Combine(directory, "Assets", "StreamingAssets");

        if (!Directory.Exists(assets))
        {
            return null;
        }

        page = Path.Combine(assets, PageName);

        if (File.Exists(page))
        {
            return page;
        }

        try
        {
            return Directory.GetDirectories(assets).Select(static folder => Path.Combine(folder, PageName)).Where(File.Exists).Order(StringComparer.Ordinal).FirstOrDefault();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Null when there is no such file, or it is outside the game's folder.
    public static string? Find(string root, string urlPath)
    {
        var relative = Uri.UnescapeDataString(urlPath).TrimStart('/');

        if (relative.Contains('\0'))
        {
            return null;
        }

        var path = Path.GetFullPath(Path.Combine(root, relative.Length == 0 ? PageName : relative));
        return path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(path) ? path : null;
    }

    public static string GetContentType(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".html" => "text/html; charset=utf-8",
            ".js" or ".mjs" => "text/javascript; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".json" => "application/json",
            ".wasm" => "application/wasm",
            ".svg" => "image/svg+xml",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".woff2" => "font/woff2",
            ".woff" => "font/woff",
            ".ttf" => "font/ttf",
            ".mp3" => "audio/mpeg",
            ".ogg" => "audio/ogg",
            ".wav" => "audio/wav",
            ".m4a" => "audio/mp4",
            ".mp4" => "video/mp4",
            ".webm" => "video/webm",
            _ => "application/octet-stream",
        };
    }
}
