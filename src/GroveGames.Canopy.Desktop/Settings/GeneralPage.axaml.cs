using Avalonia.Controls;
using GroveGames.Canopy.App;
using GroveGames.Canopy.Desktop.Updates;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Desktop.Settings;

internal sealed partial class GeneralPage : UserControl
{
    private const string Schedule = "Canopy looks for a new version when it starts and once a day.";

    private readonly Updater _updater;
    private readonly VideoLibrary? _video;
    private bool _isChecking;

    public event Action? UpdateChosen;

    public GeneralPage(Updater updater, VideoLibrary? video)
    {
        ArgumentNullException.ThrowIfNull(updater);

        _updater = updater;
        _video = video;
        InitializeComponent();
        VersionText.Text = $"{ProductName.Value} · {AppVersion.Describe()}";
        VideoPanel.IsVisible = _video is not null;
        VideoText.Text = VideoLibrary.Notice;
        VideoSwitch.IsChecked = _video?.IsOn;
        VideoSwitch.IsCheckedChanged += (_, _) => SetVideo(VideoSwitch.IsChecked == true);
        CheckButton.Click += (_, _) => Check();
        UpdateButton.Click += (_, _) => UpdateChosen?.Invoke();
        PrivacyButton.Click += (_, _) => OpenPage(ProjectPages.Privacy);
        HelpButton.Click += (_, _) => OpenPage(ProjectPages.Help);
        SourceButton.Click += (_, _) => OpenPage(ProjectPages.Repository);
        LicensesButton.Click += (_, _) => OpenPage(ProjectPages.Licenses);
        Open();
    }

    public void Open()
    {
        if (!_isChecking)
        {
            StatusText.Text = _updater.Current.IsLocal ? "You built this one yourself, so it does not look for updates." : Schedule;
        }

        Refresh();
    }

    public void Refresh()
    {
        CheckButton.IsVisible = _updater.Status == UpdateStatus.None;
        CheckButton.IsEnabled = !_isChecking && !_updater.Current.IsLocal;
        UpdateButton.IsVisible = _updater.Status != UpdateStatus.None;
        UpdateButton.IsEnabled = _updater.Status is UpdateStatus.Available or UpdateStatus.Failed;

        StatusText.Text = _updater.Status switch
        {
            UpdateStatus.Available => $"{_updater.Release!.Version} is available.",
            UpdateStatus.Downloading => $"Downloading… {_updater.Percent}%",
            UpdateStatus.Ready => "Restarting…",
            UpdateStatus.Failed => "The update did not work.",
            _ => StatusText.Text,
        };
    }

    public async void Check()
    {
        if (_isChecking || _updater.Current.IsLocal)
        {
            return;
        }

        _isChecking = true;
        StatusText.Text = "Looking for a new version…";
        Refresh();
        var found = await _updater.CheckNowAsync();
        _isChecking = false;
        StatusText.Text = found switch
        {
            UpdateCheck.NothingNewer => "You have the newest version.",
            UpdateCheck.NoAnswer => "GitHub did not answer. Check your connection and try again.",
            _ => StatusText.Text,
        };
        Refresh();
    }

    private void SetVideo(bool isOn)
    {
        if (isOn)
        {
            _video?.TurnOn();
        }
        else
        {
            _video?.TurnOff();
        }
    }

    private async void OpenPage(Uri page)
    {
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            await top.Launcher.LaunchUriAsync(page);
        }
    }
}
