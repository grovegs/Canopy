namespace GroveGames.Canopy.Host.Projects;

internal sealed class IgnoreTemplates
{
    private const string Source = "https://raw.githubusercontent.com/github/gitignore/main/";
    private const string Page = "https://github.com/github/gitignore/blob/main/";
    private const string Extension = ".gitignore";

    private static readonly string[] s_systems = ["Global/macOS", "Global/Windows"];

    private readonly HttpClient _http;

    public IgnoreTemplates(HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(http);

        _http = http;
    }

    public async Task<string?> GetAsync(IEnumerable<string> names, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(names);

        try
        {
            var parts = await Task.WhenAll(names.Where(static name => name.Length > 0).Concat(s_systems).Distinct().Select(name => GetAsync(name, cancellationToken))).ConfigureAwait(false);
            return string.Join('\n', parts);
        }
        catch (Exception exception) when (exception is HttpRequestException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    private async Task<string> GetAsync(string name, CancellationToken cancellationToken)
    {
        return $"# {Page}{name}{Extension}\n{(await _http.GetStringAsync(Source + name + Extension, cancellationToken).ConfigureAwait(false)).TrimEnd('\n')}\n";
    }
}
