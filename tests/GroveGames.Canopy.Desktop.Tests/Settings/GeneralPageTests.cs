using Avalonia.Controls;
using Avalonia.LogicalTree;
using GroveGames.Canopy.Desktop.Settings;
using GroveGames.Canopy.Desktop.Updates;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Desktop.Tests.Settings;

public sealed class GeneralPageTests
{
    private static GeneralPage Create(string data, VideoLibrary? video)
    {
        return new GeneralPage(new Updater(data, default, new HttpClient(), null, TimeProvider.System), video);
    }

    [Fact]
    public Task Video_ComputerHasItsOwn_IsNotShown()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var page = Create(Path.GetTempPath(), null);

            Assert.False(page.FindControl<StackPanel>("VideoPanel")!.IsVisible);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Video_TurnedOff_StaysOff()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;
            var page = Create(data, new VideoLibrary(data, new HttpClient(), TimeProvider.System));
            var isOn = page.FindControl<ToggleSwitch>("VideoSwitch")!;
            Assert.True(isOn.IsChecked);
            Assert.Contains(page.GetLogicalDescendants().OfType<TextBlock>(), static text => text.Text == VideoLibrary.Notice);

            isOn.IsChecked = false;
            Assert.False(new VideoLibrary(data, new HttpClient(), TimeProvider.System).IsOn);

            isOn.IsChecked = true;
            Assert.True(new VideoLibrary(data, new HttpClient(), TimeProvider.System).IsOn);
            Directory.Delete(data, recursive: true);
            return Task.CompletedTask;
        });
    }
}
