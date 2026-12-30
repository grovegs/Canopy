using Avalonia.Controls;
using GroveGames.Canopy.Desktop.Computers;
using GroveGames.Canopy.Desktop.Updates;
using GroveGames.Canopy.Host.Video;
using GroveGames.Canopy.Server;

namespace GroveGames.Canopy.Desktop.Settings;

internal sealed partial class SettingsPage : UserControl
{
    private readonly GeneralPage _general;
    private readonly AccessPage _devices;

    public event Action? Closed;
    public event Action? UpdateChosen;

    public SettingsPage(RemoteAccess access, Updater updater, VideoLibrary? video)
    {
        _general = new GeneralPage(updater, video);
        _devices = new AccessPage(access);
        InitializeComponent();
        Sections.Children.AddRange([_general, _devices]);
        _general.UpdateChosen += () => UpdateChosen?.Invoke();
        GeneralButton.Click += (_, _) => Open(SettingsSection.General);
        DevicesButton.Click += (_, _) => Open(SettingsSection.Devices);
        CloseButton.Click += (_, _) => Closed?.Invoke();
    }

    public void Open(SettingsSection section)
    {
        var isDevices = section == SettingsSection.Devices;
        _general.IsVisible = !isDevices;
        _devices.IsVisible = isDevices;
        GeneralButton.Classes.Set("selected", !isDevices);
        DevicesButton.Classes.Set("selected", isDevices);

        if (isDevices)
        {
            _devices.Open();
        }
        else
        {
            _general.Open();
        }
    }

    public void CheckForUpdates()
    {
        Open(SettingsSection.General);
        _general.Check();
    }

    public void Refresh()
    {
        _general.Refresh();
        _devices.Refresh();
    }
}
