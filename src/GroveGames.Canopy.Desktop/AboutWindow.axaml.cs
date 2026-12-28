using Avalonia.Controls;
using Avalonia.Input;
using GroveGames.Canopy.App;
using GroveGames.Canopy.Desktop.Updates;

namespace GroveGames.Canopy.Desktop;

public sealed partial class AboutWindow : Window
{
    private static readonly Uri s_help = new("https://github.com/grovegs/Canopy/blob/main/docs/install.md");
    private static readonly Uri s_support = new("https://github.com/grovegs/Canopy/issues/new/choose");
    private static readonly Uri s_licenses = new("https://github.com/grovegs/Canopy/blob/main/THIRD_PARTY_NOTICES.md");

    public AboutWindow()
    {
        InitializeComponent();
        Title = $"About {ProductName.Value}";
        NameText.Text = ProductName.Value;
        VersionText.Text = AppVersion.Describe();
        HelpButton.Click += (_, _) => OpenPage(s_help);
        SupportButton.Click += (_, _) => OpenPage(s_support);
        LicensesButton.Click += (_, _) => OpenPage(s_licenses);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key == Key.Escape)
        {
            Close();
        }
    }

    private async void OpenPage(Uri page)
    {
        await Launcher.LaunchUriAsync(page);
    }
}
