using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using GroveGames.Canopy.App.Chats;
using GroveGames.Canopy.App.Mobile;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;
using GroveGames.Canopy.Server;

namespace GroveGames.Canopy.App.Tests.Mobile;

public sealed class MobileViewTests
{
    // A phone next to a computer that has one tab open.
    private static Task RunAsync(Func<Window, MobileView, RemoteAccess, LocalWorkspaces, Task> test, double width = 400, double height = 800)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
            var game = Directory.CreateDirectory(Path.Combine(root, "Game")).FullName;
            var data = Directory.CreateDirectory(Path.Combine(root, "phone")).FullName;
            var context = SynchronizationContext.Current!;
            await using (var workspaces = new LocalWorkspaces([], [], static _ => null, Path.Combine(root, "mac"), TimeProvider.System))
            await using (var access = new RemoteAccess(Path.Combine(root, "mac"), "Studio Mac", new IPEndPoint(IPAddress.Loopback, FindFreePort()), static (_, _) => Task.FromResult(true), connection => RemoteSession.RunAsync(connection, workspaces, context), TimeProvider.System))
            await using (var computers = new RemoteComputers(data, "Phone", TimeProvider.System))
            {
                workspaces.Restore(game);
                await access.TurnOnAsync(TestContext.Current.CancellationToken);
                var view = new MobileView(computers, data, TimeProvider.System);
                var window = new Window { Width = width, Height = height, Content = view };
                window.Show();
                view.OpenLink(access.CreateLink().ToString());
                Click(window, "Connect");
                await WaitForAsync(() => FindTab(window) is not null);
                await test(window, view, access, workspaces);
                window.Close();
            }

            Directory.Delete(root, recursive: true);
        });
    }

    private static int FindFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static Button? Find(Window window, string text)
    {
        return window.GetLogicalDescendants().OfType<Button>().FirstOrDefault(button => button.IsShown() && (Equals(button.Content, text) || button.GetLogicalDescendants().OfType<TextBlock>().Any(block => block.Text == text)));
    }

    private static Button? FindTab(Window window)
    {
        return Find(window, "Game");
    }

    private static void Click(Window window, string text)
    {
        Click(Find(window, text)!);
    }

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static bool ShowsChat(Window window)
    {
        return window.GetLogicalDescendants().OfType<ChatPane>().Any(static pane => pane.IsShown());
    }

    private static bool ShowsGame(Window window)
    {
        return window.GetLogicalDescendants().OfType<Border>().Any(static area => area.Name == "GameArea" && area.IsShown());
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();

        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), "Timed out.");
            await Task.Delay(5);
        }
    }

    [Fact]
    public Task Tab_OnAPhone_ShowsChatOrGame()
    {
        return RunAsync((window, view, _, _) =>
        {
            Click(FindTab(window)!);
            Assert.True(ShowsChat(window));
            Assert.False(ShowsGame(window));

            Click(Find(window, "Game")!);
            Assert.False(ShowsChat(window));
            Assert.True(ShowsGame(window));

            Assert.True(view.GoBack());
            Assert.False(ShowsGame(window));
            Assert.NotNull(Find(window, "Connect to another computer"));
            Assert.False(view.GoBack());
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Tab_OnATablet_ShowsBothSides()
    {
        return RunAsync((window, _, _, _) =>
        {
            Click(FindTab(window)!);

            Assert.True(ShowsChat(window));
            Assert.True(ShowsGame(window));
            Assert.Null(Find(window, "Chat"));
            Assert.NotNull(Find(window, "Tabs"));
            return Task.CompletedTask;
        }, 1100, 800);
    }

    [Fact]
    public Task MessageBox_WhileWriting_TakesASecondLine()
    {
        return RunAsync(async (window, _, _, _) =>
        {
            Click(FindTab(window)!);
            var input = window.GetLogicalDescendants().OfType<TextBox>().Single(static box => box.Name == "Input");
            var send = window.GetLogicalDescendants().OfType<Button>().Single(static button => button.Name == "SendButton");
            Assert.False(input.IsFocused);
            Assert.Equal(Grid.GetRow(send), Grid.GetRow(input));

            input.Text = "jump higher";
            await WaitForAsync(() => Grid.GetRow(input) < Grid.GetRow(send));
            Assert.Contains("accent", send.Classes);

            input.Text = string.Empty;
            await WaitForAsync(() => Grid.GetRow(input) == Grid.GetRow(send));
            Assert.DoesNotContain("accent", send.Classes);
        });
    }

    [Fact]
    public Task Leave_NewWindowInsteadOfReturn_ShowsTheTabAgain()
    {
        return RunAsync((window, view, _, _) =>
        {
            Click(FindTab(window)!);
            view.Leave();
            Assert.False(ShowsChat(window));

            window.Content = null;
            var next = new Window { Width = 400, Height = 800, Content = view };
            next.Show();

            Assert.True(ShowsChat(next));
            next.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Tab_ClosedOnTheComputer_ReturnsToTheList()
    {
        return RunAsync(async (window, _, _, workspaces) =>
        {
            Click(FindTab(window)!);

            await workspaces.CloseAsync(workspaces.All[0]);

            await WaitForAsync(() => Find(window, "Connect to another computer") is not null);
            Assert.False(ShowsChat(window));
        });
    }

    [Fact]
    public Task Remove_Computer_AsksFirst()
    {
        return RunAsync(async (window, _, _, _) =>
        {
            Click(window.GetLogicalDescendants().OfType<Button>().Single(static button => AutomationProperties.GetName(button) == "More about Studio Mac"));
            Assert.NotNull(FindTab(window));

            Click(window, "Remove this computer");

            await WaitForAsync(() => FindTab(window) is null);
            Assert.NotNull(Find(window, "Connect to your computer"));
        });
    }
}
