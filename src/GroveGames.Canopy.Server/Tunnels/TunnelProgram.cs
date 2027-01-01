using System.Formats.Tar;
using System.IO.Compression;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Server.Tunnels;

internal sealed class TunnelProgram
{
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
            await VerifiedDownload.SaveAsync(_http, _release.Address, _release.Hash, download, _timeProvider, cancellationToken).ConfigureAwait(false);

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

            await NewProgram.WaitUntilItStartsAsync(program, _timeProvider, cancellationToken).ConfigureAwait(false);
            File.Move(program, path, overwrite: true);
            return path;
        }
        finally
        {
            File.Delete(download);
            File.Delete(program);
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
