using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using GroveGames.Canopy.Host.Agents;

namespace GroveGames.Canopy.App.Mobile;

internal sealed partial class SettingsPage : UserControl
{
    private readonly AgentConsent _consent;

    public event Action<Uri>? PageRequested;

    public SettingsPage(AgentConsent consent)
    {
        ArgumentNullException.ThrowIfNull(consent);

        _consent = consent;
        InitializeComponent();
        VersionText.Text = $"Canopy  ·  {AppVersion.Describe()}";
        AddPage("Privacy", "What Canopy keeps and what it sends", ProjectPages.Privacy);
        AddPage("Help", "Ask a question or report a problem", ProjectPages.Help);
        AddPage("Source code", "Canopy is open source", ProjectPages.Repository);
        AddPage("Licenses", "The open source software in Canopy", ProjectPages.Licenses);
    }

    public void Show()
    {
        Agents.Children.Clear();

        foreach (var agent in _consent.Allowed)
        {
            Agents.Children.Add(CreateAgent(agent));
        }

        AgentsSection.IsVisible = Agents.Children.Count > 0;
    }

    private void AddPage(string text, string details, Uri page)
    {
        About.Children.Add(ListRow.Create(string.Empty, ListRow.CreateText(text, details, false), null, () => PageRequested?.Invoke(page)));
    }

    private Grid CreateAgent(string agent)
    {
        var text = ListRow.CreateText(agent, AgentMaker.Find(agent) ?? string.Empty, false);
        text.Margin = new Thickness(12);
        var button = new Button { Content = "Ask again", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        button.Classes.Add("pill");
        button.Click += (_, _) =>
        {
            _consent.TakeBack(agent);
            Show();
        };
        Grid.SetColumn(button, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { text, button } };
    }
}
