using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Server.Tunnels;

// Downloads cloudflared once. Nothing of it is used unless it is exactly the file Canopy was tested with.
internal sealed class TunnelProgram
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromMinutes(10);

    private readonly string _directory;
    private readonly TunnelRelease _release;
    private readonly HttpClient _http;
    private readonly TimeProvider _timeProvider;

    public TunnelProgram(string directory, TunnelRelease release, HttpClient http, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _directory = directory;
        _release = release;
        _http = http;
        _timeProvider = timeProvider;
    }

    // Returns its path. Throws InvalidDataException when the download is another file.
    public async Task<string> GetAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(_directory, _release.Name);

        if (File.Exists(path))
        {
            return path;
        }

        PrivateFiles.CreateDirectory(_directory);
        var download = path + ".download";
        var program = path + ".new";

        try
        {
            await DownloadAsync(download, cancellationToken).ConfigureAwait(false);

            if (_release.IsArchive)
            {
                await ExtractAsync(download, program, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                File.Move(download, program, overwrite: true);
            }

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            File.Move(program, path, overwrite: true);
            return path;
        }
        finally
        {
            File.Delete(download);
            File.Delete(program);
        }
    }

    private async Task DownloadAsync(string path, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(s_timeout, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        using var response = await _http.GetAsync(_release.Address, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using (var file = PrivateFiles.Open(path, FileMode.Create))
        {
            await response.Content.CopyToAsync(file, linked.Token).ConfigureAwait(false);
        }

        await using var written = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(written, linked.Token).ConfigureAwait(false);

        if (!Convert.ToHexString(hash).Equals(_release.Hash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"{_release.File} is not the file Canopy expects.");
        }
    }

    private static async Task ExtractAsync(string archive, string target, CancellationToken cancellationToken)
    {
        await using var file = File.OpenRead(archive);
        await using var unzipped = new GZipStream(file, CompressionMode.Decompress);
        await using var tar = new TarReader(unzipped);

        while (await tar.GetNextEntryAsync(copyData: false, cancellationToken).ConfigureAwait(false) is { } entry)
        {
            if (entry.Name == "cloudflared")
            {
                await entry.ExtractToFileAsync(target, overwrite: true, cancellationToken).ConfigureAwait(false);
                return;
            }
        }

        throw new InvalidDataException("The archive has no cloudflared.");
    }
}
