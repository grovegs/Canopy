using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using GroveGames.Canopy.Host.Agents;

namespace GroveGames.Canopy.App.Mobile;

internal sealed partial class SettingsPage : UserControl
{
    private const string PrivacyIcon = "M8,1.5 L13.5,3.5 V7.5 C13.5,11 11,13.4 8,14.5 C5,13.4 2.5,11 2.5,7.5 V3.5 Z M5.6,8 L7.4,9.8 L10.6,6.2";
    private const string HelpIcon = "M8,1.5 A6.5,6.5 0 1 1 8,14.5 A6.5,6.5 0 1 1 8,1.5 M6,6.2 A2,2 0 1 1 8.9,8 C8.2,8.4 8,8.8 8,9.4 M8,11.6 V11.7";
    private const string CodeIcon = "M5,4 L1.5,8 L5,12 M11,4 L14.5,8 L11,12 M9.2,2.8 L6.8,13.2";
    private const string LicensesIcon = "M3.5,1.5 H9.5 L12.5,4.5 V14.5 H3.5 Z M9.5,1.5 V4.5 H12.5 M6,8 H10 M6,11 H10";
    private const string OutsideIcon = "M4,12 L12,4 M6,4 H12 V10";

    private readonly AgentConsent _consent;

    public event Action<Uri>? PageRequested;

    public SettingsPage(AgentConsent consent)
    {
        ArgumentNullException.ThrowIfNull(consent);

        _consent = consent;
        InitializeComponent();
        VersionText.Text = $"Canopy  ·  {AppVersion.Describe()}";
        AddLink(PrivacyIcon, "Privacy policy", ProjectPages.Privacy);
        AddLink(HelpIcon, "Help and support", ProjectPages.Help);
        AddLink(CodeIcon, "Source code", ProjectPages.Repository);
        AddLink(LicensesIcon, "Licenses", ProjectPages.Licenses);
    }

    public void Show()
    {
        Agents.Children.Clear();

        foreach (var agent in _consent.Allowed)
        {
            AddRow(Agents, CreateAgent(agent), 20);
        }

        AgentsSection.IsVisible = Agents.Children.Count > 0;
    }

    private static void AddRow(StackPanel card, Control row, double inset)
    {
        if (card.Children.Count > 0)
        {
            var divider = new Border { Margin = new Thickness(inset, 0, 20, 0) };
            divider.Classes.Add("divider");
            card.Children.Add(divider);
        }

        card.Children.Add(row);
    }

    private void AddLink(string icon, string text, Uri page)
    {
        var outside = ListRow.CreateDrawing(OutsideIcon, 1.4);
        outside.Width = outside.Height = 12;
        AddRow(Links, ListRow.Create(icon, ListRow.CreateText(text, string.Empty, false), outside, () => PageRequested?.Invoke(page)), 54);
    }

    private Grid CreateAgent(string agent)
    {
        var text = ListRow.CreateText(agent, AgentMaker.Find(agent) ?? string.Empty, false);
        text.Margin = new Thickness(20, 12);
        var button = new Button { Content = "Stop allowing", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 10, 12, 10) };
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
