using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Video;

public sealed class VideoLibrary
{
    public const string Notice = "OpenH264 Video Codec provided by Cisco Systems, Inc.";

    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(15);

    private readonly string _directory;
    private readonly string _offPath;
    private readonly HttpClient _http;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock;
    private Task? _loading;
    private volatile bool _isOn;

    public bool IsOn => _isOn;

    public VideoLibrary(string dataDirectory, HttpClient http, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _directory = Path.Combine(dataDirectory, "video");
        _offPath = Path.Combine(_directory, "off");
        _http = http;
        _timeProvider = timeProvider;
        _lock = new Lock();
        _isOn = !File.Exists(_offPath);
        OpenH264.Allow(_isOn);
    }

    public static VideoLibrary? CreateIfNeeded(string dataDirectory, TimeProvider timeProvider)
    {
        return AppleMedia.IsSupported || AndroidMedia.IsSupported || OpenH264Release.FindForThisComputer() is null ? null : new VideoLibrary(dataDirectory, new HttpClient(), timeProvider);
    }

    public void TurnOn()
    {
        File.Delete(_offPath);
        Set(true);
    }

    public void TurnOff()
    {
        PrivateFiles.Open(_offPath, FileMode.Create).Dispose();
        Set(false);
    }

    public async Task PrepareAsync(CancellationToken cancellationToken)
    {
        await Task.Run(static () => VideoCodec.CanEncode, cancellationToken).ConfigureAwait(false);

        if (!_isOn || OpenH264.IsReady)
        {
            return;
        }

        Task loading;

        lock (_lock)
        {
            if (_loading is null || _loading.IsCompleted)
            {
                _loading = LoadAsync();
            }

            loading = _loading;
        }

        try
        {
            await loading.WaitAsync(s_patience, _timeProvider, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
        }
    }

    private void Set(bool isOn)
    {
        _isOn = isOn;
        OpenH264.Allow(isOn);
    }

    private async Task LoadAsync()
    {
        if (OpenH264Release.FindForThisComputer() is not { } release)
        {
            return;
        }

        try
        {
            OpenH264.TryLoad(await OpenH264Program.GetAsync(_directory, release, _http, _timeProvider, CancellationToken.None).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or OperationCanceledException or UnauthorizedAccessException)
        {
        }
    }
}
