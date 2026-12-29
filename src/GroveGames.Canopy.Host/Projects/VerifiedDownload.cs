using System.Security.Cryptography;

namespace GroveGames.Canopy.Host.Projects;

internal static class VerifiedDownload
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromMinutes(10);

    public static async Task SaveAsync(HttpClient http, Uri address, string hash, string path, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(address);
        ArgumentException.ThrowIfNullOrEmpty(hash);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(timeProvider);

        using var timeout = new CancellationTokenSource(s_timeout, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        using var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using (var file = PrivateFiles.Open(path, FileMode.Create))
        {
            await response.Content.CopyToAsync(file, linked.Token).ConfigureAwait(false);
        }

        await using var written = File.OpenRead(path);
        var actual = await SHA256.HashDataAsync(written, linked.Token).ConfigureAwait(false);

        if (!Convert.ToHexString(actual).Equals(hash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"{Path.GetFileName(address.LocalPath)} is not the file Canopy expects.");
        }
    }
}
