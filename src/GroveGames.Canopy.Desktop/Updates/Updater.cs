using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;

namespace GroveGames.Canopy.Desktop.Updates;

// Looks for a newer version once a day. It downloads and installs only when the user says so.
internal sealed class Updater : IAsyncDisposable
{
    private static readonly TimeSpan s_interval = TimeSpan.FromDays(1);
    private static readonly TimeSpan s_downloadTime = TimeSpan.FromMinutes(30);

    private readonly string _directory;
    private readonly AppVersion _current;
    private readonly HttpClient _http;
    private readonly IUpdateInstaller? _installer;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationTokenSource _disposeSource;
    private Task _checking;
    private Release? _release;
    private volatile UpdateStatus _status;
    private volatile int _percent;
    private bool _disposed;

    public UpdateStatus Status => _status;
    public int Percent => _percent;
    public Release? Release => _release;

    // Comes from any thread.
    public event Action? Changed;

    // Without an installer Canopy only tells that there is a newer version.
    public Updater(string dataDirectory, AppVersion current, HttpClient http, IUpdateInstaller? installer, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _directory = Path.Combine(dataDirectory, "updates");
        _current = current;
        _http = http;
        _installer = installer;
        _timeProvider = timeProvider;
        _disposeSource = new CancellationTokenSource();
        _checking = Task.CompletedTask;
    }

    public static Updater CreateForThisApp(string dataDirectory, TimeProvider timeProvider)
    {
        var current = AppVersion.FindOfThisApp();
        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Canopy");
        IUpdateInstaller? installer = null;

        if (OperatingSystem.IsMacOS() && MacUpdateInstaller.FindBundle(Environment.ProcessPath) is { } bundle)
        {
            installer = new MacUpdateInstaller(bundle);
        }
        else if (OperatingSystem.IsWindows() && WindowsUpdateInstaller.IsInstalled(AppContext.BaseDirectory))
        {
            installer = new WindowsUpdateInstaller();
        }

        return new Updater(dataDirectory, current, http, installer, timeProvider);
    }

    public void Start()
    {
        if (!_current.IsLocal)
        {
            _checking = Task.Run(() => CheckAsync(_disposeSource.Token));
        }
    }

    // Afterwards the update is ready, or has failed.
    public async Task DownloadAsync()
    {
        if (_release is not { File: { } address } release || _installer is null || _status is not (UpdateStatus.Available or UpdateStatus.Failed))
        {
            return;
        }

        Show(UpdateStatus.Downloading);
        var path = Path.Combine(_directory, Path.GetFileName(address.LocalPath));

        try
        {
            Directory.CreateDirectory(_directory);
            await DownloadAsync(address, release.Hash, path, _disposeSource.Token).ConfigureAwait(false);
            await _installer.PrepareAsync(path, _disposeSource.Token).ConfigureAwait(false);
            Show(UpdateStatus.Ready);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or Win32Exception or OperationCanceledException)
        {
            Show(UpdateStatus.Failed);
        }
    }

    // The last thing Canopy does.
    public void Install()
    {
        if (_status == UpdateStatus.Ready)
        {
            _installer!.Install();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _disposeSource.CancelAsync().ConfigureAwait(false);
        await _checking.ConfigureAwait(false);
        _disposeSource.Dispose();
        _http.Dispose();
    }

    private async Task CheckAsync(CancellationToken cancellationToken)
    {
        CleanUp();

        try
        {
            while (true)
            {
                if (_status is UpdateStatus.None or UpdateStatus.Available)
                {
                    await FindAsync(cancellationToken).ConfigureAwait(false);
                }

                await Task.Delay(s_interval, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Canopy closes.
        }
    }

    private async Task FindAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await _http.GetStreamAsync(ReleaseFeed.Address, cancellationToken).ConfigureAwait(false);
            using var releases = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

            if (ReleaseFeed.FindNewest(releases.RootElement, _current, _installer?.FileEnding ?? string.Empty) is { } release && _status is UpdateStatus.None or UpdateStatus.Available)
            {
                _release = release;
                Show(UpdateStatus.Available);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or KeyNotFoundException or InvalidOperationException or UriFormatException)
        {
            // Offline, or GitHub has a problem. The next day is soon enough.
        }
    }

    private async Task DownloadAsync(Uri address, string hash, string path, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(s_downloadTime, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        using var response = await _http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var source = await response.Content.ReadAsStreamAsync(linked.Token).ConfigureAwait(false);

        await using (var file = File.Create(path))
        {
            var buffer = new byte[81920];
            var (length, total) = (response.Content.Headers.ContentLength ?? 0, 0L);
            int count;

            while ((count = await source.ReadAsync(buffer, linked.Token).ConfigureAwait(false)) > 0)
            {
                sha.AppendData(buffer, 0, count);
                await file.WriteAsync(buffer.AsMemory(0, count), linked.Token).ConfigureAwait(false);
                total += count;
                ShowPercent(length > 0 ? (int)(total * 100 / length) : 0);
            }
        }

        if (!Convert.ToHexString(sha.GetHashAndReset()).Equals(hash, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(path);
            throw new InvalidDataException("The download is not the published file.");
        }
    }

    private void CleanUp()
    {
        try
        {
            _installer?.CleanUp();

            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The setup program may still run. The next start tries again.
        }
    }

    private void ShowPercent(int percent)
    {
        if (percent != _percent)
        {
            _percent = percent;
            Changed?.Invoke();
        }
    }

    private void Show(UpdateStatus status)
    {
        _status = status;
        Changed?.Invoke();
    }
}
