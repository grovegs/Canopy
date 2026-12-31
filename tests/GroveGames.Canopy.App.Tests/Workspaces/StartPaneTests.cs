using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GroveGames.Canopy.App.Workspaces;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Tests.Workspaces;

public sealed class StartPaneTests
{
    private static readonly ImmutableArray<RecentProject> s_games =
    [
        new("Kingdom", "/games/Kingdom", "Unity", "M0,0 L8,8"),
        new("Tower", "/games/Tower", "Unity", "M0,0 L8,8"),
        new("Miner", "/games/Miner", "Godot", "M0,0 L8,8"),
        new("İstanbul", "/games/Istanbul", "Godot", "M0,0 L8,8"),
        new("Pong", "/games/Pong", "HTML", "M0,0 L8,8"),
        new("Notes", "/games/Notes", string.Empty, string.Empty),
    ];

    [Fact]
    public Task Search_PartOfAName_ShowsTheGamesWithIt()
    {
        return RunAsync(s_games, (pane, search) =>
        {
            search.Text = "tOW";
            Assert.Equal(["Tower"], GetGames(pane));

            search.Text = "istan";
            Assert.Equal(["İstanbul"], GetGames(pane));

            search.Text = "nothing";
            Assert.Empty(GetGames(pane));

            search.Text = string.Empty;
            Assert.Equal(6, GetGames(pane).Length);
        });
    }

    [Fact]
    public Task Engine_Chosen_ShowsItsGamesOnly()
    {
        return RunAsync(s_games, (pane, search) =>
        {
            Click(pane, "Godot");
            Assert.Equal(["Miner", "İstanbul"], GetGames(pane));

            search.Text = "mine";
            Assert.Equal(["Miner"], GetGames(pane));

            search.Text = string.Empty;
            Click(pane, "All");
            Assert.Equal(6, GetGames(pane).Length);
        });
    }

    [Fact]
    public Task Search_AfterAGameWasChosen_StartsOver()
    {
        return RunAsync(s_games, (pane, search) =>
        {
            search.Text = "pong";
            Assert.Equal(["Pong"], GetGames(pane));

            pane.GetVisualDescendants().OfType<Button>().First(static button => button.Classes.Contains("row")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pane.ShowProjects(s_games);

            Assert.Equal(6, GetGames(pane).Length);
        });
    }

    [Fact]
    public Task Search_ShortList_IsNotShown()
    {
        return RunAsync(s_games[..5], (pane, search) =>
        {
            Assert.False(search.IsEffectivelyVisible);
            Assert.Equal(5, GetGames(pane).Length);
        });
    }

    [Fact]
    public Task Opening_Game_ShowsWhichOneAndTakesNoOther()
    {
        return RunAsync(s_games, (pane, search) =>
        {
            pane.SetOpening("/games/Miner");
            pane.ShowProjects(s_games);
            GetGames(pane);
            var row = pane.GetVisualDescendants().OfType<Button>().Single(static button => button.Classes.Contains("row") && button.GetVisualDescendants().OfType<Spinner>().Any());
            Assert.Equal("Miner", row.GetVisualDescendants().OfType<TextBlock>().First().Text);
            Assert.False(row.IsEffectivelyEnabled);

            pane.SetOpening(null);

            GetGames(pane);
            Assert.All(pane.GetVisualDescendants().OfType<Button>().Where(static button => button.Classes.Contains("row")), static button => Assert.True(button.IsEffectivelyEnabled && !button.GetVisualDescendants().OfType<Spinner>().Any()));
        });
    }

    [Fact]
    public Task NewTab_BelowEveryProject_OpensThatProject()
    {
        return RunAsync(s_games, (pane, search) =>
        {
            RecentProject chosen = default;
            pane.ProjectChosen += project => chosen = project;
            GetGames(pane);
            Assert.Equal(s_games.Length, pane.GetVisualDescendants().OfType<TextBlock>().Count(static text => text.Text == "New tab"));

            pane.GetVisualDescendants().OfType<Button>().Single(static button => Avalonia.Automation.AutomationProperties.GetName(button) == "New tab in Tower").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.Equal("Tower", chosen.Name);
        });
    }

    [Fact]
    public Task ShowFound_SeveralProjects_CanBeSearchedAndChosen()
    {
        return RunAsync(s_games, (pane, search) =>
        {
            RecentProject chosen = default;
            pane.ProjectChosen += project => chosen = project;
            pane.ShowFound("/work", [.. Enumerable.Range(1, 50).Select(static number => new RecentProject($"Game {number}", $"/work/games/Game {number}", "HTML", "M0,0 L8,8"))]);
            Assert.Equal(50, GetGames(pane).Length);

            search.Text = "game 42";
            Assert.Equal(["Game 42"], GetGames(pane));

            ClickRow(pane, "Game 42");
            Assert.Equal("Game 42", chosen.Name);

            pane.ShowProjects(s_games);
            Assert.Equal(6, GetGames(pane).Length);
        });
    }

    [Fact]
    public Task ShowFound_Nothing_CanStillBeOpened()
    {
        return RunAsync(s_games, (pane, search) =>
        {
            RecentProject chosen = default;
            pane.ProjectChosen += project => chosen = project;
            pane.ShowFound("/work/Empty", []);

            pane.GetVisualDescendants().OfType<Button>().Single(static button => Equals(button.Content, "Open it anyway")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.Equal("/work/Empty", chosen.Directory);
        });
    }

    [Fact]
    public Task Remove_EveryProject_IsOffered()
    {
        return RunAsync([new("Kingdom", "/games/Kingdom", "Unity", "M0,0 L8,8"), .. s_games[1..]], (pane, search) =>
        {
            RecentProject removed = default;
            pane.RemoveRequested += project => removed = project;
            GetGames(pane);
            pane.GetVisualDescendants().OfType<Button>().Single(static button => Avalonia.Automation.AutomationProperties.GetName(button) == "Remove Kingdom from list").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("Kingdom", removed.Name);
        });
    }

    [Fact]
    public Task Tabs_ClosedOnes_AreBelowTheirProject()
    {
        RecentTab[] tabs = [.. Enumerable.Range(1, 5).Select(static number => new RecentTab($"id{number}", $"Work {number}", default, number > 1, false))];

        return RunAsync([new("Kingdom", "/games/Kingdom", "Unity", "M0,0 L8,8", [.. tabs]), .. s_games[1..]], (pane, search) =>
        {
            RecentTab chosen = default;
            RecentTab deleted = default;
            pane.TabChosen += tab => chosen = tab;
            pane.DeleteRequested += tab => deleted = tab;
            Assert.Equal(["Kingdom", "Work 1", "Work 2", "Work 3", "Show all 5", "Tower"], GetGames(pane)[..6]);

            ClickRow(pane, "Show all 5");
            Assert.Equal(["Kingdom", "Work 1", "Work 2", "Work 3", "Work 4", "Work 5", "Tower"], GetGames(pane)[..7]);

            search.Text = "work 4";
            Assert.Equal(["Kingdom", "Work 4"], GetGames(pane));
            Assert.DoesNotContain(pane.GetVisualDescendants().OfType<TextBlock>(), static text => text.Text == "New tab");

            ClickRow(pane, "Work 4");
            Assert.Equal("id4", chosen.Id);
            pane.GetVisualDescendants().OfType<Button>().Single(static button => Avalonia.Automation.AutomationProperties.GetName(button) == "Delete Work 4").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("id4", deleted.Id);

            search.Text = "work 1";
            GetGames(pane);
            Assert.DoesNotContain(pane.GetVisualDescendants().OfType<Button>(), static button => Avalonia.Automation.AutomationProperties.GetName(button)?.StartsWith("Delete", StringComparison.Ordinal) == true);
        });
    }

    private static Task RunAsync(ImmutableArray<RecentProject> games, Action<StartPane, TextBox> test)
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var pane = new StartPane(string.Empty);
            var window = new Window { Width = 500, Height = 800, Content = pane };
            pane.ShowProjects(games);
            window.Show();
            test(pane, (TextBox)((Panel)pane.FindControl<Decorator>("FilterHost")!.Child!).Children[0]);
            window.Close();
            return Task.CompletedTask;
        });
    }

    private static string[] GetGames(StartPane pane)
    {
        Dispatcher.UIThread.RunJobs();
        pane.UpdateLayout();
        return [.. pane.GetVisualDescendants().OfType<Button>().Where(static button => button.Classes.Contains("row")).Select(static button => button.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()?.Text).OfType<string>().Where(static text => text != "New tab")];
    }

    private static void ClickRow(StartPane pane, string text)
    {
        pane.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("row") && button.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()?.Text == text).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static void Click(StartPane pane, string label)
    {
        pane.UpdateLayout();
        pane.GetVisualDescendants().OfType<Button>().Single(button => button.Content is string text && text == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
}
