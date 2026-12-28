using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Server.Tunnels;

// Gives this computer an address on the internet through a tunnel of Cloudflare, without an account.
// The address lasts as long as cloudflared runs, so it keeps running when Canopy closes, and the next Canopy goes on with it.
public sealed class Tunnel : IAsyncDisposable
{
    private const int StatusPort = 47811;
    private const string AddressSuffix = ".trycloudflare.com";
    private static readonly Uri s_service = new("https://api.trycloudflare.com/");
    private static readonly TimeSpan s_poll = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan s_answerTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_startTimeout = TimeSpan.FromSeconds(45);

    // Whoever asks for a new name too early is told for a minute that it does not exist.
    private static readonly TimeSpan s_settle = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_watch = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan s_patience = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan s_firstRetry = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan s_maxRetry = TimeSpan.FromMinutes(10);

    private readonly string _statePath;
    private readonly string _configPath;
    private readonly HttpClient _http;
    private readonly Func<CancellationToken, Task<string>> _getProgram;
    private readonly TimeProvider _timeProvider;
    private CancellationTokenSource _stopSource;
    private Task _task;
    private volatile Uri? _address;
    private volatile TunnelStatus _status;
    private bool _disposed;

    public Uri? Address => _address;
    public TunnelStatus Status => _status;

    // Comes from any thread.
    public event Action? Changed;

    public Tunnel(string dataDirectory, TimeProvider timeProvider) : this(dataDirectory, new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, null, timeProvider)
    {
    }

    internal Tunnel(string dataDirectory, HttpClient http, Func<CancellationToken, Task<string>>? getProgram, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var directory = Path.Combine(dataDirectory, "remote", "tunnel");
        _statePath = Path.Combine(directory, "running");
        _configPath = Path.Combine(directory, "config.yml");
        _http = http;
        _getProgram = getProgram ?? new TunnelProgram(directory, TunnelRelease.FindForThisComputer(), http, timeProvider).GetAsync;
        _timeProvider = timeProvider;
        _stopSource = new CancellationTokenSource();
        _task = Task.CompletedTask;
    }

    // Leads to this port of this computer.
    public void Start(int port)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_status != TunnelStatus.Off)
        {
            return;
        }

        _stopSource.Dispose();
        _stopSource = new CancellationTokenSource();
        _status = TunnelStatus.Starting;
        _task = Task.Run(() => RunAsync(port, _stopSource.Token));
    }

    // Also gives up the address.
    public async Task StopAsync()
    {
        await LeaveAsync().ConfigureAwait(false);
        End();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await LeaveAsync().ConfigureAwait(false);
        _stopSource.Dispose();
        _http.Dispose();
    }

    private async Task LeaveAsync()
    {
        await _stopSource.CancelAsync().ConfigureAwait(false);
        await _task.ConfigureAwait(false);
        _address = null;
        _status = TunnelStatus.Off;
    }

    private async Task RunAsync(int port, CancellationToken cancellationToken)
    {
        var retry = s_firstRetry;

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var address = await FindAsync(port, cancellationToken).ConfigureAwait(false) ?? await OpenAsync(port, cancellationToken).ConfigureAwait(false);
                Show(TunnelStatus.Ready, address);
                retry = s_firstRetry;
                await WatchAsync(cancellationToken).ConfigureAwait(false);
                End();
                Show(TunnelStatus.Starting, null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or HttpRequestException or Win32Exception or TimeoutException or OperationCanceledException)
            {
                End();
                Show(TunnelStatus.Failed, null);
                await Task.Delay(retry, _timeProvider, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                retry = retry * 2 < s_maxRetry ? retry * 2 : s_maxRetry;
            }
        }
    }

    // One that an earlier Canopy opened.
    private async Task<Uri?> FindAsync(int port, CancellationToken cancellationToken)
    {
        using var process = FindProcess(port);
        var address = process is null ? null : await ReadAddressAsync(cancellationToken).ConfigureAwait(false);

        if (address is null)
        {
            End();
        }

        return address;
    }

    private async Task<Uri> OpenAsync(int port, CancellationToken cancellationToken)
    {
        var program = await _getProgram(cancellationToken).ConfigureAwait(false);

        // Without one of its own it takes the one the user may have for another tunnel.
        await using (var config = PrivateFiles.Open(_configPath, FileMode.Create))
        {
            await config.WriteAsync("no-autoupdate: true\n"u8.ToArray(), cancellationToken).ConfigureAwait(false);
        }

        Launch(program, port);
        var start = _timeProvider.GetTimestamp();

        while (true)
        {
            await Task.Delay(s_poll, _timeProvider, cancellationToken).ConfigureAwait(false);

            if (await IsConnectedAsync(cancellationToken).ConfigureAwait(false) && await ReadAddressAsync(cancellationToken).ConfigureAwait(false) is { } address)
            {
                await Task.Delay(s_settle, _timeProvider, cancellationToken).ConfigureAwait(false);
                return address;
            }

            if (_timeProvider.GetElapsedTime(start) > s_startTimeout)
            {
                throw new TimeoutException("The tunnel did not open.");
            }
        }
    }

    private void Launch(string program, int port)
    {
        // It writes to nothing, because it would end with the first line after Canopy has closed.
        var start = new ProcessStartInfo(program) { UseShellExecute = false, StartDetached = true };

        foreach (var argument in (ReadOnlySpan<string>)["tunnel", "--config", _configPath, "--no-autoupdate", "--management-diagnostics=false", "--metrics", $"127.0.0.1:{StatusPort}", "--url", $"http://localhost:{port}"])
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var name in start.Environment.Keys.Where(static name => name.StartsWith("TUNNEL_", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            start.Environment.Remove(name);
        }

        using var process = Process.Start(start) ?? throw new IOException($"Could not start {program}.");
        using var state = new StreamWriter(PrivateFiles.Open(_statePath, FileMode.Create));
        state.Write(string.Create(CultureInfo.InvariantCulture, $"{process.Id} {process.StartTime.ToUniversalTime().Ticks} {port}"));
    }

    // Returns when the tunnel is broken for good. After a pause of the network it comes back by itself, with the same address.
    private async Task WatchAsync(CancellationToken cancellationToken)
    {
        var connectedAt = _timeProvider.GetTimestamp();

        while (true)
        {
            await Task.Delay(s_watch, _timeProvider, cancellationToken).ConfigureAwait(false);

            if (await IsConnectedAsync(cancellationToken).ConfigureAwait(false))
            {
                connectedAt = _timeProvider.GetTimestamp();
                continue;
            }

            using var process = FindProcess(null);

            if (process is null || (_timeProvider.GetElapsedTime(connectedAt) > s_patience && await GetAsync(s_service, cancellationToken).ConfigureAwait(false) is not null))
            {
                return;
            }
        }
    }

    private async Task<bool> IsConnectedAsync(CancellationToken cancellationToken)
    {
        return await GetAsync(new Uri($"http://127.0.0.1:{StatusPort}/ready"), cancellationToken).ConfigureAwait(false) is { Status: HttpStatusCode.OK };
    }

    private async Task<Uri?> ReadAddressAsync(CancellationToken cancellationToken)
    {
        if (await GetAsync(new Uri($"http://127.0.0.1:{StatusPort}/quicktunnel"), cancellationToken).ConfigureAwait(false) is not { Status: HttpStatusCode.OK, Text: var text })
        {
            return null;
        }

        try
        {
            using var json = JsonDocument.Parse(text);
            var host = json.RootElement.TryGetProperty("hostname", out var value) ? value.GetString() : null;
            return host?.EndsWith(AddressSuffix, StringComparison.Ordinal) == true && Uri.TryCreate($"wss://{host}/", UriKind.Absolute, out var address) ? address : null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // Another program has the port.
            return null;
        }
    }

    // Returns null when nobody answers.
    private async Task<(HttpStatusCode Status, string Text)?> GetAsync(Uri address, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(s_answerTimeout, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);

        try
        {
            using var response = await _http.GetAsync(address, linked.Token).ConfigureAwait(false);
            return (response.StatusCode, await response.Content.ReadAsStringAsync(linked.Token).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    // The number of a process is used again after it ended, so the time it started has to match too.
    private Process? FindProcess(int? port)
    {
        if (!File.Exists(_statePath) || File.ReadAllText(_statePath).Split(' ') is not [var id, var startedAt, var openPort]
            || !int.TryParse(id, CultureInfo.InvariantCulture, out var processId) || !long.TryParse(startedAt, CultureInfo.InvariantCulture, out var ticks)
            || (port is not null && openPort != port.Value.ToString(CultureInfo.InvariantCulture)))
        {
            return null;
        }

        Process? process = null;

        try
        {
            process = Process.GetProcessById(processId);

            if (!process.HasExited && Math.Abs(process.StartTime.ToUniversalTime().Ticks - ticks) < TimeSpan.TicksPerSecond * 2)
            {
                return process;
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // It ended, or belongs to somebody else.
        }

        process?.Dispose();
        return null;
    }

    private void End()
    {
        try
        {
            using var process = FindProcess(null);
            process?.Kill();
            File.Delete(_statePath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            // It ended by itself in the meantime.
        }
    }

    private void Show(TunnelStatus status, Uri? address)
    {
        _address = address;
        _status = status;
        Changed?.Invoke();
    }
}
