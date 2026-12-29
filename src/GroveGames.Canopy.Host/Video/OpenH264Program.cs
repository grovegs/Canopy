using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Video;

internal static class OpenH264Program
{
    public static async Task<string> GetAsync(string directory, OpenH264Release release, HttpClient http, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var path = Path.Combine(directory, release.File);

        if (File.Exists(path))
        {
            return path;
        }

        var download = path + ".download";
        var library = path + ".new";

        try
        {
            await VerifiedDownload.SaveAsync(http, release.Address, release.Hash, download, timeProvider, cancellationToken).ConfigureAwait(false);
            var content = Bzip2.Decompress(await File.ReadAllBytesAsync(download, cancellationToken).ConfigureAwait(false));

            await using (var file = PrivateFiles.Open(library, FileMode.Create))
            {
                await file.WriteAsync(content, cancellationToken).ConfigureAwait(false);
            }

            File.Move(library, path, overwrite: true);
            return path;
        }
        finally
        {
            File.Delete(download);
            File.Delete(library);
        }
    }
}
