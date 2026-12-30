using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Html;

internal static class HtmlCapture
{
    public const string Id = "cpgpicegjmepjbngpbmjmmjbanlfbmbf";
    public const string Page = "chrome-extension://" + Id + "/capture.html";

    private const string Resources = "GroveGames.Canopy.Host.Engines.Html.Capture.";
    private static readonly string[] s_files = ["manifest.json", "capture.html", "capture.js"];

    public static async Task WriteAsync(string directory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        foreach (var name in s_files)
        {
            await using var resource = typeof(HtmlCapture).Assembly.GetManifestResourceStream(Resources + name)!;
            await using var file = PrivateFiles.Open(Path.Combine(directory, name), FileMode.Create);
            await resource.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
        }
    }
}
