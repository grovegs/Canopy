using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Html;

internal static class BrowserRunner
{
    private const string Resources = "GroveGames.Canopy.Host.Engines.Html.Runner.";
    private static readonly string[] s_files = ["package.json", "main.js"];

    public static string ReadPageScript()
    {
        using var reader = new StreamReader(typeof(BrowserRunner).Assembly.GetManifestResourceStream(Resources + "page.js")!);
        return reader.ReadToEnd();
    }

    public static async Task WriteAsync(string directory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);

        foreach (var name in s_files)
        {
            await using var resource = typeof(BrowserRunner).Assembly.GetManifestResourceStream(Resources + name)!;
            await using var file = PrivateFiles.Open(Path.Combine(directory, name), FileMode.Create);
            await resource.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
        }
    }
}
