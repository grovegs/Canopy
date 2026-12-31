using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GroveGames.Canopy.App.Workspaces;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Tests.Workspaces;

public sealed class StartDialogTests
{
    [Fact]
    public Task ShowFound_SeveralProjects_CanBeSearchedAndChosen()
    {
        return RunAsync(dialog =>
        {
            RecentProject chosen = default;
            dialog.ProjectChosen += project => chosen = project;
            dialog.ShowFound("/work", [.. Enumerable.Range(1, 50).Select(static number => new RecentProject($"Game {number}", $"/work/games/Game {number}", "HTML", "M0,0 L8,8"))]);
            Assert.Equal(50, GetRows(dialog).Length);

            dialog.GetVisualDescendants().OfType<TextBox>().Single().Text = "game 42";
            Click(Assert.Single(GetRows(dialog)));

            Assert.Equal("Game 42", chosen.Name);
            Assert.False(dialog.IsVisible);
        });
    }

    [Fact]
    public Task ShowFound_Nothing_CanStillBeOpened()
    {
        return RunAsync(dialog =>
        {
            RecentProject chosen = default;
            dialog.ProjectChosen += project => chosen = project;
            dialog.ShowFound("/work/Empty", []);

            Click(Find(dialog, "Open it anyway"));

            Assert.Equal("/work/Empty", chosen.Directory);
        });
    }

    [Fact]
    public Task Close_WhileGitIsSetUp_StaysOpen()
    {
        return RunAsync(dialog =>
        {
            dialog.ShowMessage("Something", "happened");
            Click(Find(dialog, "Close"));
            Assert.False(dialog.IsVisible);
            Assert.False(dialog.Close());

            dialog.ShowSettingUp();
            Assert.False(dialog.Close());
            Assert.True(dialog.IsVisible);

            dialog.Hide();
            Assert.False(dialog.IsVisible);
        });
    }

    [Fact]
    public Task Cancel_OnAPhone_TakesThePlaceOfTheCross()
    {
        return RunAsync(dialog =>
        {
            dialog.ShowAlreadyOpen(new RecentProject("Game", "/work/Game", string.Empty, string.Empty), 1, string.Empty, canSetUp: true);
            Assert.False(Find(dialog, "Close").IsEffectivelyVisible);

            Click(Find(dialog, "Cancel"));

            Assert.False(dialog.IsVisible);
        }, isTouch: true);
    }

    private static Task RunAsync(Action<StartDialog> test, bool isTouch = false)
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var dialog = new StartDialog(isTouch);
            var window = new Window { Width = 500, Height = 800, Content = dialog };
            window.Show();
            test(dialog);
            window.Close();
            return Task.CompletedTask;
        });
    }

    private static Button[] GetRows(StartDialog dialog)
    {
        Dispatcher.UIThread.RunJobs();
        dialog.UpdateLayout();
        return [.. dialog.GetVisualDescendants().OfType<Button>().Where(static button => button.Classes.Contains("row"))];
    }

    private static Button Find(StartDialog dialog, string label)
    {
        dialog.UpdateLayout();
        return dialog.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, label) || AutomationProperties.GetName(button) == label);
    }

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
}
