using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.App.Motions;
using GroveGames.Canopy.App.Workspaces;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Chats;

internal sealed class UsageButton : Button
{
    private const int HighUsed = 80;
    private const double FullTurn = 360;
    private const double MenuWidth = 250;

    private static readonly TimeSpan s_day = TimeSpan.FromDays(1);
    private static readonly TimeSpan s_week = TimeSpan.FromDays(7);

    private readonly IWorkspace _workspace;
    private readonly TimeProvider _timeProvider;
    private readonly StackPanel _items;
    private readonly Flyout _flyout;
    private readonly Arc _used;
    private readonly TextBlock _number;

    protected override Type StyleKeyOverride => typeof(Button);

    public UsageButton(IWorkspace workspace, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _workspace = workspace;
        _timeProvider = timeProvider;
        var ring = new Ellipse();
        ring.Classes.Add("usage");
        _used = new Arc { StartAngle = -FullTurn / 4 };
        _used.Classes.Add("usage");
        _number = new TextBlock { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _items = new StackPanel { Spacing = 14, Width = MenuWidth, Margin = new Thickness(8) };
        _flyout = new GrowingFlyout { Content = _items, Placement = PlacementMode.BottomEdgeAlignedRight };
        _flyout.Opening += (_, _) => ShowItems();
        Flyout = _flyout;
        Content = new Panel { Children = { ring, _used, _number } };
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        Classes.AddRange(["round", "quiet"]);
        workspace.StateChanged += ShowUsed;
        ShowUsed();
    }

    public void UseTouch()
    {
        _flyout.VerticalOffset = -PaneLayout.TouchButtonSize;
        _flyout.HorizontalOffset = PaneLayout.TouchButtonSize;
    }

    private void ShowUsed()
    {
        var usage = _workspace.State.Usage;
        IsVisible = !usage.IsEmpty;

        if (usage.IsEmpty)
        {
            return;
        }

        var used = FindMost(usage, _timeProvider.GetUtcNow());
        _used.SweepAngle = FullTurn * used / 100;
        _used.Classes.Set("high", used >= HighUsed);
        _number.Text = used.ToString(CultureInfo.InvariantCulture);
        ToolTip.SetTip(this, $"{used}% used");
        AutomationProperties.SetName(this, $"Usage: {used}% used");
    }

    private void ShowItems()
    {
        ShowUsed();
        _items.Children.Clear();
        var state = _workspace.State;
        var now = _timeProvider.GetUtcNow();
        _items.Children.Add(new TextBlock { Text = $"{state.AgentName} usage", FontWeight = FontWeight.Medium });

        foreach (var meter in state.Usage)
        {
            _items.Children.Add(CreateItem(meter, now));
        }
    }

    private StackPanel CreateItem(AgentMeter meter, DateTimeOffset now)
    {
        var used = meter.GetUsed(now);
        var name = new TextBlock { Text = meter.Scope.Length > 0 ? $"{meter.Name}, {meter.Scope}" : meter.Name, TextTrimming = TextTrimming.CharacterEllipsis };
        var amount = new TextBlock { Text = $"{used}% used", Margin = new Thickness(12, 0, 0, 0) };
        Grid.SetColumn(amount, 1);
        var track = new Border();
        track.Classes.Add("usage");
        Grid.SetColumnSpan(track, 2);
        var bar = new Border();
        bar.Classes.AddRange(["usage", "used"]);
        bar.Classes.Set("high", used >= HighUsed);
        var item = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { name, amount } },
                new Grid { ColumnDefinitions = [new ColumnDefinition(used, GridUnitType.Star), new ColumnDefinition(100 - used, GridUnitType.Star)], Children = { track, bar } },
            },
        };

        if (meter.ResetsAt is { } reset && !meter.HasReset(now))
        {
            var text = new TextBlock { Text = DescribeReset(reset, now), FontSize = 12 };
            text.Classes.Add("secondary");
            item.Children.Add(text);
        }

        return item;
    }

    private string DescribeReset(DateTimeOffset reset, DateTimeOffset now)
    {
        var local = TimeZoneInfo.ConvertTime(reset, _timeProvider.LocalTimeZone);
        var format = reset - now < s_day ? "'Resets at' HH:mm" : reset - now < s_week ? "'Resets on' dddd" : "'Resets on' MMMM d";
        return local.ToString(format, CultureInfo.InvariantCulture);
    }

    private static int FindMost(ImmutableArray<AgentMeter> usage, DateTimeOffset now)
    {
        var (shared, scoped) = (-1, -1);

        foreach (var meter in usage)
        {
            if (meter.Scope.Length == 0)
            {
                shared = Math.Max(shared, meter.GetUsed(now));
            }
            else
            {
                scoped = Math.Max(scoped, meter.GetUsed(now));
            }
        }

        return shared >= 0 ? shared : scoped;
    }
}
