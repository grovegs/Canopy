using System.Collections.Immutable;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using GroveGames.Canopy.App.Chats;
using GroveGames.Canopy.App.Computers;
using GroveGames.Canopy.App.Mobile;
using GroveGames.Canopy.App.Motions;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;
using GroveGames.Canopy.Server;

namespace GroveGames.Canopy.App.Tests.Mobile;

public sealed class MobileViewTests
{
    private const string LongTask = "a long task";
    private const string Unsaved = "Unsaved";
    private const string Reconnecting = "Reconnecting…";

    private sealed class TestTimeProvider : TimeProvider
    {
        private long _skipped;

        public void Skip(TimeSpan time)
        {
            Interlocked.Add(ref _skipped, time.Ticks);
        }

        public override DateTimeOffset GetUtcNow()
        {
            return System.GetUtcNow().AddTicks(Interlocked.Read(ref _skipped));
        }

        public override long GetTimestamp()
        {
            return System.GetTimestamp() + (long)(TimeSpan.FromTicks(Interlocked.Read(ref _skipped)).TotalSeconds * TimestampFrequency);
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var isWait = dueTime >= TimeSpan.FromSeconds(2) && dueTime != TimeSpan.FromSeconds(5) && dueTime.Milliseconds == 0;

            if (isWait)
            {
                Skip(dueTime);
            }

            return System.CreateTimer(callback, state, isWait ? TimeSpan.FromMilliseconds(20) : dueTime, period);
        }
    }

    private sealed class TestSession : IAgentSession
    {
        private readonly Channel<AgentEvent> _events;

        public ChannelReader<AgentEvent> Events => _events.Reader;

        public TestSession()
        {
            _events = Channel.CreateUnbounded<AgentEvent>();
        }

        public Task SendAsync(string text, ImmutableArray<string> files, CancellationToken cancellationToken)
        {
            _events.Writer.TryWrite(text == LongTask ? AgentEvent.ToolStarted("Reading Player.cs") : AgentEvent.TurnCompleted(false, string.Empty));
            return Task.CompletedTask;
        }

        public Task<bool> GiveAsync(string id, string text, ImmutableArray<string> files, CancellationToken cancellationToken)
        {
            return Task.FromResult(false);
        }

        public Task<bool> TakeBackAsync(string id, CancellationToken cancellationToken)
        {
            return Task.FromResult(false);
        }

        public Task InterruptAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task AnswerAsync(string permissionId, AgentPermissionAnswer answer, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            _events.Writer.TryComplete();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestAgent : IAgent
    {
        private readonly AgentUsage _usage;

        public string Id => "test";
        public string Name => "Test";
        public string Icon => "M1,8 H15";
        public string InstallCommand => string.Empty;
        public ImmutableArray<AgentSignInMethod> SignInMethods => [];
        public bool LocksChats => true;
        public AgentUsage Usage => _usage;

        public TestAgent()
        {
            _usage = new AgentUsage();
        }

        public Task<bool> IsInstalledAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(true);
        }

        public Task<AgentInstallResult> InstallAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(AgentInstallResult.Installed);
        }

        public Task<AgentStatus> GetStatusAsync(string directory, CancellationToken cancellationToken)
        {
            return Task.FromResult(AgentStatus.Ready);
        }

        public Task<bool> SignInAsync(string methodId, CancellationToken cancellationToken)
        {
            return Task.FromResult(true);
        }

        public Task<AgentFeatures> GetFeaturesAsync(string directory, ImmutableArray<AgentSetting> chosen, CancellationToken cancellationToken)
        {
            var value = chosen.FirstOrDefault(static setting => setting.Id == "model").Value;
            var mode = chosen.FirstOrDefault(static setting => setting.Id == "mode").Value;
            return Task.FromResult(new AgentFeatures([new AgentOption("model", "Model", value.Length > 0 ? value : "big", [new AgentChoice("big", "Big 1 (long context)", "Thinks long"), new AgentChoice("small", "Small 1", string.Empty)]), new AgentOption("mode", "Mode", mode.Length > 0 ? mode : "manual", [new AgentChoice("manual", "Ask first", "Asks before each change"), new AgentChoice("auto", "Auto", "Asks only when it is risky")])], [new AgentCommand("compact", "Make room"), new AgentCommand("context", "Show what is used")]));
        }

        public string GetChatVersion(string sessionId)
        {
            return string.Empty;
        }

        public Task<string?> FindHolderAsync(string sessionId, CancellationToken cancellationToken)
        {
            return Task.FromResult<string?>(null);
        }

        public Task<bool> CloseHolderAsync(string sessionId, string holder, CancellationToken cancellationToken)
        {
            return Task.FromResult(false);
        }

        public Task<IAgentSession> StartAsync(AgentSessionOptions options, CancellationToken cancellationToken)
        {
            return Task.FromResult<IAgentSession>(new TestSession());
        }
    }

    private sealed class TestEngine : IEngine
    {
        public string Name => "Engine";
        public string Icon => "M0,0 L16,16";
        public ImmutableArray<EngineCommand> Commands => [];

        public bool Supports(string directory)
        {
            return true;
        }

        public string? FindGameIcon(string directory)
        {
            return null;
        }

        public string GetIgnoreTemplate(string directory)
        {
            return "Unity";
        }

        public string GetInstructions(string directory)
        {
            return string.Empty;
        }

        public IGameStream? GetStream(string directory)
        {
            return null;
        }

        public Task ResizeAsync(string directory, GameSize size, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task<EngineResult> OpenAsync(string directory, string answer, CancellationToken cancellationToken)
        {
            return Task.FromResult(EngineResult.Open());
        }

        public Task<string> RunAsync(string directory, string command, CancellationToken cancellationToken)
        {
            return Task.FromResult(string.Empty);
        }

        public async Task<EngineResult> WaitAsync(string directory, EngineStatus known, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return EngineResult.Closed();
        }

        public Task AnswerAsync(string directory, string answer, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task<EngineResult> CloseAsync(string directory, string answer, CancellationToken cancellationToken)
        {
            return Task.FromResult(directory.EndsWith(Unsaved, StringComparison.Ordinal) ? EngineResult.Question("Save the scene?", string.Empty, [new EngineChoice(EngineChoiceKind.Answer, "Save", "save")]) : EngineResult.Closed());
        }
    }

    private readonly TestTimeProvider _time;
    private int _sessions;

    public MobileViewTests()
    {
        _time = new TestTimeProvider();
    }

    private Task RunAsync(Func<Window, MobileView, RemoteAccess, LocalWorkspaces, Task> test, double width = 400, double height = 800, bool hasAgent = true)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
            var game = Directory.CreateDirectory(Path.Combine(root, "Game")).FullName;
            var data = Directory.CreateDirectory(Path.Combine(root, "phone")).FullName;
            var context = SynchronizationContext.Current!;
            await using (var workspaces = new LocalWorkspaces(hasAgent ? [new TestAgent()] : [], [new TestEngine()], static _ => null, Path.Combine(root, "mac"), TimeProvider.System))
            await using (var access = new RemoteAccess(Path.Combine(root, "mac"), "Studio Mac", new IPEndPoint(IPAddress.Loopback, FindFreePort()), static (_, _) => Task.FromResult(true), connection => ServeAsync(connection, workspaces, context), null, TimeProvider.System))
            await using (var computers = new RemoteComputers(data, "Phone", null, _time))
            {
                workspaces.Restore(game);
                await access.TurnOnAsync(TestContext.Current.CancellationToken);
                var view = new MobileView(computers, data, _time);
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

    private Task ServeAsync(RemoteConnection connection, LocalWorkspaces workspaces, SynchronizationContext context)
    {
        Interlocked.Increment(ref _sessions);
        return RemoteSession.RunAsync(connection, workspaces, context);
    }

    private static Button FindSettings(Window window)
    {
        return window.GetLogicalDescendants().OfType<Button>().Single(static button => button.Name == "SettingsButton" && button.IsShown());
    }

    private static int FindFreePort()
    {
        while (true)
        {
            var port = Random.Shared.Next(20000, 30000);

            try
            {
                using var listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
                return port;
            }
            catch (SocketException)
            {
            }
        }
    }

    private static Button? Find(Window window, string text)
    {
        return window.GetLogicalDescendants().OfType<Button>().FirstOrDefault(button => button.IsShown() && (Equals(button.Content, text) || AutomationProperties.GetName(button) == text || button.GetLogicalDescendants().OfType<TextBlock>().Any(block => block.Text == text)));
    }

    private static Button FindMenuItem(ChatMenu menu, string label)
    {
        menu.Close();
        menu.Flyout!.ShowAt(menu);
        return ((Control)((Flyout)menu.Flyout).Content!).GetLogicalDescendants().OfType<Button>().Single(button => button.GetLogicalDescendants().OfType<TextBlock>().Any(text => text.Text == label));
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

    private static double GetTop(Window window, string name)
    {
        window.UpdateLayout();
        return window.GetLogicalDescendants().OfType<Control>().Single(control => control.Name == name && control.IsShown()).TranslatePoint(default, window)!.Value.Y;
    }

    private static bool ShowsText(Window window, string part)
    {
        return window.GetLogicalDescendants().OfType<TextBlock>().Any(text => text.IsShown() && text.Text?.Contains(part, StringComparison.Ordinal) == true);
    }

    private static TextBox? FindInput(Window window)
    {
        return window.GetLogicalDescendants().OfType<TextBox>().SingleOrDefault(static box => box.Name == "Input" && box.IsShown());
    }

    private static bool ShowsChat(Window window)
    {
        return window.GetLogicalDescendants().OfType<ChatPane>().Any(static pane => pane.IsShown());
    }

    private static bool ShowsGame(Window window)
    {
        return window.GetLogicalDescendants().OfType<Border>().Any(static area => area.Name == "GameArea" && area.IsShown());
    }

    private static string GetShownName(Window window)
    {
        var names = window.GetLogicalDescendants().OfType<AgentOptionsButton>().Single().GetLogicalDescendants().OfType<FirstFitPanel>().Single();
        return names.Shown is TextBlock text ? text.Inlines!.Text ?? string.Empty : string.Empty;
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();

        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), "Timed out.");
            await Task.Delay(5);
        }
    }

    [Theory]
    [InlineData(400, 800)]
    [InlineData(800, 400)]
    public Task Welcome_WithoutAComputer_LeadsToTheSteps(double width, double height)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;

            await using (var computers = new RemoteComputers(data, "Phone", null, TimeProvider.System))
            {
                var view = new MobileView(computers, data, TimeProvider.System);
                var window = new Window { Width = width, Height = height, Content = view };
                window.Show();

                Click(FindSettings(window));
                Assert.NotNull(Find(window, "Privacy policy"));
                Assert.Null(Find(window, "Stop allowing"));
                Assert.True(view.GoBack());

                Click(window, "Connect to your computer");
                Assert.NotNull(Find(window, "github.com/grovegs/Canopy"));

                Assert.Null(Find(window, "Cancel"));
                Assert.NotNull(Find(window, "Try an example"));

                Click(window, "Close");
                Assert.Null(Find(window, "github.com/grovegs/Canopy"));

                view.OpenLink("canopy://pair?");
                Assert.NotNull(Find(window, "Connect"));
                Assert.Null(Find(window, "github.com/grovegs/Canopy"));

                Assert.True(view.GoBack());
                Assert.Null(Find(window, "Connect"));
                Assert.False(view.GoBack());
                window.Close();
            }

            Directory.Delete(data, recursive: true);
        });
    }

    [Fact]
    public Task Example_WithoutAComputer_HasAGameAndAChatAndEndsAtHome()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;

            await using (var computers = new RemoteComputers(data, "Phone", null, TimeProvider.System))
            {
                var view = new MobileView(computers, data, TimeProvider.System);
                var window = new Window { Width = 400, Height = 800, Content = view };
                window.Show();

                Click(window, "Try an example");
                Assert.True(ShowsChat(window));
                Click(window.GetLogicalDescendants().OfType<Button>().Single(static button => button.Name == "GameButton" && button.IsShown()));
                Assert.True(ShowsGame(window));

                Assert.True(view.GoBack());
                Assert.True(ShowsChat(window));
                Assert.True(view.GoBack());
                Assert.NotNull(Find(window, "Try an example"));
                Assert.False(view.GoBack());

                Click(window, "Try an example");
                Assert.True(ShowsChat(window));
                window.Close();
            }

            Directory.Delete(data, recursive: true);
        });
    }

    [Theory]
    [InlineData(320, "", "")]
    [InlineData(392, "Big 1", "Big 1")]
    [InlineData(1300, "Big 1 (long context)", "Big 1 (long context)")]
    public Task Options_WhileTheAgentWorks_KeepTheModeAndTheNameThatFits(double width, string idle, string working)
    {
        return RunAsync(async (window, _, _, _) =>
        {
            Click(FindTab(window)!);
            await WaitForAsync(() => ShowsChat(window));
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<TextBox>().Any(static box => box.Name == "Input" && box.IsShown()));
            var input = window.GetLogicalDescendants().OfType<TextBox>().Single(static box => box.Name == "Input" && box.IsShown());
            input.Focus();
            input.Text = LongTask;
            window.UpdateLayout();
            Assert.Equal(idle, GetShownName(window));
            Click(window, "Send");
            await WaitForAsync(() => Find(window, "Allow") is not null);
            Click(window, "Allow");
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<Button>().Any(static button => button.Name == "StopButton" && button.IsShown()));
            input.Focus();
            input.Text = "and faster";
            window.UpdateLayout();

            Assert.True(window.GetLogicalDescendants().OfType<ModeButton>().Single().GetLogicalDescendants().OfType<TextBlock>().Single().IsShown());
            Assert.Equal(working, GetShownName(window));
        }, width, 790);
    }

    [Fact]
    public Task MessageBox_Closed_HasTheSameSpaceAboveAndBelow()
    {
        return RunAsync(async (window, view, _, _) =>
        {
            Click(FindTab(window)!);
            await WaitForAsync(() => FindInput(window) is not null);
            window.UpdateLayout();
            var box = window.GetLogicalDescendants().OfType<Border>().Single(static border => border.Name == "MessageBox" && border.IsShown());
            var send = Find(window, "Send")!;

            var above = send.TranslatePoint(default, box)!.Value.Y;
            var below = box.Bounds.Height - above - send.Bounds.Height;

            Assert.Equal(above, below, 0.5);
        });
    }

    [Fact]
    public Task Game_OnAPhone_OpensFromItsChatAndLeadsBack()
    {
        return RunAsync(async (window, view, _, _) =>
        {
            Click(FindTab(window)!);
            await WaitForAsync(() => Find(window, "Show the game") is not null);
            Assert.True(ShowsChat(window));
            Assert.False(ShowsGame(window));

            Click(window, "Show the game");
            Assert.False(ShowsChat(window));
            Assert.True(ShowsGame(window));

            Click(window, "Back");
            Assert.True(ShowsChat(window));

            Click(window, "Back to the list");
            Assert.False(ShowsChat(window));
            Assert.NotNull(Find(window, "Open a project"));
            Assert.False(view.GoBack());
        });
    }

    [Fact]
    public Task Game_WithoutAnAgent_CanBeReached()
    {
        return RunAsync(async (window, _, _, _) =>
        {
            Click(FindTab(window)!);
            await WaitForAsync(() => Find(window, "Show the game") is not null);

            Click(window, "Show the game");

            Assert.True(ShowsGame(window));
        }, hasAgent: false);
    }

    [Fact]
    public Task Tab_AfterLeavingFromTheGame_OpensItsChat()
    {
        return RunAsync(async (window, view, _, _) =>
        {
            Click(FindTab(window)!);
            await WaitForAsync(() => Find(window, "Show the game") is not null);
            Click(window, "Show the game");
            view.GoBack();
            view.GoBack();

            Click(FindTab(window)!);

            Assert.True(ShowsChat(window));
            Assert.False(ShowsGame(window));
        });
    }

    [Fact]
    public Task Swipe_ToTheRight_FollowsTheFingerAndGoesBack()
    {
        return RunAsync(async (window, view, _, _) =>
        {
            Motion.SetCurrent(view, new Motion(TimeProvider.System, static () => true));
            Click(FindTab(window)!);
            await WaitForFramesAsync(window, () => FindHome(window) is null);

            using var finger = await DragAsync(window, new Point(100, 300), new Point(330, 310));

            Assert.True(ShowsChat(window));
            Assert.NotNull(FindHome(window));
            window.TouchEnd(finger, new Point(330, 310));
            await WaitForFramesAsync(window, () => !ShowsChat(window));
            Assert.NotNull(FindHome(window));
        });
    }

    [Fact]
    public Task Swipe_WithLessMotion_StillGoesBack()
    {
        return RunAsync(async (window, view, _, _) =>
        {
            Motion.SetCurrent(view, new Motion(TimeProvider.System, static () => false));
            Click(FindTab(window)!);
            Assert.Null(FindHome(window));

            using var finger = await DragAsync(window, new Point(100, 300), new Point(360, 300));
            window.TouchEnd(finger, new Point(360, 300));

            Assert.False(ShowsChat(window));
            Assert.NotNull(FindHome(window));
        });
    }

    [Fact]
    public Task Swipe_LetGoEarly_ComesBack()
    {
        return RunAsync(async (window, view, _, _) =>
        {
            Motion.SetCurrent(view, new Motion(TimeProvider.System, static () => true));
            Click(FindTab(window)!);
            await WaitForFramesAsync(window, () => FindHome(window) is null);

            using var finger = await DragAsync(window, new Point(100, 300), new Point(180, 300));
            Assert.NotNull(FindHome(window));
            await Task.Delay(100, TestContext.Current.CancellationToken);
            window.TouchEnd(finger, new Point(180, 300));

            await WaitForFramesAsync(window, () => FindHome(window) is null);
            Assert.True(ShowsChat(window));
        });
    }

    [Fact]
    public Task Swipe_UpAndDown_LeavesTheChat()
    {
        return RunAsync(async (window, view, _, _) =>
        {
            Motion.SetCurrent(view, new Motion(TimeProvider.System, static () => true));
            Click(FindTab(window)!);
            await WaitForFramesAsync(window, () => FindHome(window) is null);

            using var finger = await DragAsync(window, new Point(100, 200), new Point(160, 400));

            Assert.Null(FindHome(window));
            window.TouchEnd(finger, new Point(160, 400));
            Assert.True(ShowsChat(window));
        });
    }

    [Fact]
    public Task Swipe_DownOnASheet_ClosesIt()
    {
        return RunAsync(async (window, view, _, _) =>
        {
            Motion.SetCurrent(view, new Motion(TimeProvider.System, static () => true));
            Click(window, "Studio Mac");
            var panel = window.GetLogicalDescendants().OfType<Border>().Single(static border => border.Name == "ComputersPanel");
            var top = GetTop(window, "ComputersHost");
            var opened = Stopwatch.StartNew();
            await WaitForFramesAsync(window, () => opened.ElapsedMilliseconds > 500);

            using (var finger = await DragAsync(window, new Point(200, top + 20), new Point(200, top + 50)))
            {
                await Task.Delay(100, TestContext.Current.CancellationToken);
                window.TouchEnd(finger, new Point(200, top + 50));
            }

            Assert.True(panel.IsVisible);
            Assert.True(panel.IsHitTestVisible);

            using (var finger = await DragAsync(window, new Point(200, top + 20), new Point(200, top + 180)))
            {
                window.TouchEnd(finger, new Point(200, top + 180));
            }

            await WaitForFramesAsync(window, () => !panel.IsVisible);
        });
    }

    [Fact]
    public Task NewTab_OnAPhone_LeadsBackToTheList()
    {
        return RunAsync((window, _, _, _) =>
        {
            Click(window, "Open a project");
            Assert.Null(Find(window, "Open a project"));

            Click(window, "Back");
            Assert.NotNull(Find(window, "Open a project"));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Tab_OnATablet_ShowsBothSides()
    {
        return RunAsync(async (window, _, _, _) =>
        {
            Click(FindTab(window)!);
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<TextBox>().Any(static box => box.Name == "Input" && box.IsShown()));

            Assert.True(ShowsChat(window));
            Assert.True(ShowsGame(window));
            Assert.Null(Find(window, "Show the game"));
            Assert.NotNull(Find(window, "Back to the list"));
        }, 1100, 800);
    }

    [Fact]
    public Task Send_FirstMessageToAnAgent_AsksOnceUntilTakenBack()
    {
        return RunAsync(async (window, view, _, workspaces) =>
        {
            Click(FindTab(window)!);
            var input = window.GetLogicalDescendants().OfType<TextBox>().Single(static box => box.Name == "Input");
            var send = window.GetLogicalDescendants().OfType<Button>().Single(static button => button.Name == "SendButton");
            await WaitForAsync(() => input.IsShown() && workspaces.All[0].State.AgentName.Length > 0);
            var messages = workspaces.All[0].Messages;

            input.Focus();
            input.Text = "jump higher";
            Click(send);
            Assert.NotNull(Find(window, "Allow"));
            Assert.False(input.IsFocused);
            Click(window, "Cancel");
            Assert.Equal("jump higher", input.Text);
            Assert.Empty(messages);

            Click(send);
            Click(window, "Allow");
            await WaitForAsync(() => messages.Any(static message => message.Text == "jump higher"));

            input.Text = "and faster";
            await WaitForAsync(() =>
            {
                Click(send);
                Assert.Null(Find(window, "Allow"));
                return messages.Any(static message => message.Text == "and faster");
            });

            Assert.True(view.GoBack());
            Click(FindSettings(window));
            Assert.NotNull(Find(window, "Privacy policy"));
            Click(window, "Stop allowing");
            Assert.Null(Find(window, "Stop allowing"));
            Assert.True(view.GoBack());
            await WaitForAsync(() => FindTab(window) is not null);
            Click(FindTab(window)!);
            input.Text = "once more";
            await WaitForAsync(() =>
            {
                Click(send);
                return Find(window, "Allow") is not null;
            });
        });
    }

    [Fact]
    public Task Menu_Rename_AsksForTheName()
    {
        return RunAsync(async (window, view, _, workspaces) =>
        {
            Click(FindTab(window)!);
            var box = window.GetLogicalDescendants().OfType<TextBox>().Single(static box => box.Name == "NameBox");
            var menu = window.GetLogicalDescendants().OfType<ChatMenu>().Single();
            await WaitForAsync(() => menu.IsShown());
            Click(FindMenuItem(menu, "Rename"));
            Assert.True(box.IsShown());
            Assert.True(box.IsFocused);
            Assert.Equal("Game", box.Text);
            Assert.False(Find(window, "Save")!.IsEffectivelyEnabled);

            box.Text = "Other";
            Assert.True(Find(window, "Save")!.IsEffectivelyEnabled);
            Assert.NotNull(Find(window, "Cancel"));
            Assert.True(view.GoBack());
            Assert.False(box.IsShown());
            Assert.True(ShowsChat(window));

            Click(FindMenuItem(menu, "Rename"));
            Assert.Equal("Game", box.Text);
            box.Text = " Goblins ";
            Click(window, "Save");
            Assert.False(box.IsShown());
            Assert.False(box.IsFocused);
            await WaitForAsync(() => workspaces.All[0].State.Title == "Goblins");
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<TextBlock>().Any(static text => text.IsShown() && text.Text == "Goblins"));
            Assert.True(view.GoBack());
            await WaitForAsync(() => Find(window, "Goblins") is not null);
        });
    }

    [Fact]
    public Task MessageBox_WhileWriting_TakesASecondLine()
    {
        return RunAsync(async (window, _, _, _) =>
        {
            Click(FindTab(window)!);
            var input = window.GetLogicalDescendants().OfType<TextBox>().Single(static box => box.Name == "Input");
            var send = window.GetLogicalDescendants().OfType<Button>().Single(static button => button.Name == "SendButton");
            await WaitForAsync(() => input.IsShown());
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

            await WaitForAsync(() => Find(window, "Open a project") is not null);
            Assert.False(ShowsChat(window));
        });
    }

    [Fact]
    public Task Tab_ClosedFromThePhone_NeitherOffersToOpenItNorStartsTheNextOne()
    {
        return RunAsync(async (window, _, _, workspaces) =>
        {
            var other = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(((LocalWorkspace)workspaces.All[0]).Project.Directory)!, "Other")).FullName;
            await workspaces.OpenAsync(other);
            await WaitForAsync(() => Find(window, "Other") is not null);
            var closed = workspaces.All[0];
            var texts = new List<string>();
            Click(FindTab(window)!);
            await WaitForAsync(() => closed.State.IsStarted && window.GetLogicalDescendants().OfType<TextBox>().Any(static box => box.Name == "Input" && box.IsShown()));
            closed.StateChanged += () => texts.Add(closed.State.Engine.Text);
            var menu = window.GetLogicalDescendants().OfType<ChatMenu>().Single(static menu => menu.IsShown());

            Click(FindMenuItem(menu, "Close tab"));
            Assert.NotNull(Find(window, "Open a project"));
            Assert.False(FindTab(window)!.IsEnabled);
            Assert.True(ShowsText(window, "Closing…"));
            await WaitForAsync(() => FindTab(window) is null);

            Assert.Contains("Closing Engine…", texts);
            Assert.DoesNotContain("Engine is closed.", texts);
            Assert.False(Assert.Single(workspaces.All).State.IsStarted);
        });
    }

    [Fact]
    public Task Quit_StoppedByAQuestion_OffersToOpenTheEngineThatClosed()
    {
        return RunAsync(async (window, _, _, workspaces) =>
        {
            var closed = (LocalWorkspace)workspaces.All[0];
            await workspaces.OpenAsync(Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(closed.Project.Directory)!, Unsaved)).FullName);
            var asking = workspaces.All[1];
            closed.Start();
            asking.Start();
            await WaitForAsync(() => closed.State.Engine.Text.StartsWith("Engine is ready", StringComparison.Ordinal) && asking.State.Engine.Text.StartsWith("Engine is ready", StringComparison.Ordinal));

            Assert.Same(asking, await workspaces.QuitAsync(null, string.Empty));

            Assert.Equal("Open Engine", Assert.Single(closed.State.Engine.Actions).Label);
            Assert.True(asking.State.IsAsking);
        });
    }

    [Fact]
    public Task Tab_WhoseEngineAsksBeforeClosing_NeedsAnAnswerInTheList()
    {
        return RunAsync(async (window, _, _, workspaces) =>
        {
            await workspaces.OpenAsync(Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(((LocalWorkspace)workspaces.All[0]).Project.Directory)!, Unsaved)).FullName);
            await WaitForAsync(() => Find(window, Unsaved) is not null);
            Click(window, Unsaved);
            await WaitForAsync(() => workspaces.All[1].State.IsStarted && FindInput(window) is not null);

            Click(FindMenuItem(window.GetLogicalDescendants().OfType<ChatMenu>().Single(static menu => menu.IsShown()), "Close tab"));

            await WaitForAsync(() => ShowsText(window, "Needs an answer"));
            Assert.True(Find(window, Unsaved)!.IsEnabled);
            Assert.False(ShowsText(window, "Closing…"));
        });
    }

    [Fact]
    public Task Chat_ConnectionLost_StaysReadableAndSendsOnlyWhenItIsBack()
    {
        return RunAsync(async (window, view, access, _) =>
        {
            Click(FindTab(window)!);
            await WaitForAsync(() => FindInput(window) is not null);
            FindInput(window)!.Text = "Make it faster";
            Assert.True(Find(window, "Send")!.IsEnabled);
            window.UpdateLayout();
            var places = (GetTop(window, "LeaveButton"), GetTop(window, "Scroller"), GetTop(window, "MessageBox"));
            await access.TurnOffAsync();

            await WaitForAsync(() => !Find(window, "Send")!.IsEnabled);
            Assert.True(ShowsChat(window));
            Assert.Equal("Make it faster", FindInput(window)!.Text);
            await WaitForAsync(() => ShowsText(window, "Not connected"));
            Assert.True(ShowsChat(window));
            Assert.NotNull(Find(window, "Try again"));
            Assert.Null(Find(window, "Remove"));
            window.UpdateLayout();
            Assert.Equal(places, (GetTop(window, "LeaveButton"), GetTop(window, "Scroller"), GetTop(window, "MessageBox")));

            view.Leave();
            _time.Skip(TimeSpan.FromMinutes(30));
            view.Return();
            Assert.True(ShowsText(window, Reconnecting));
            Assert.Null(Find(window, "Try again"));

            await access.TurnOnAsync(TestContext.Current.CancellationToken);
            await WaitForAsync(() => Find(window, "Send")!.IsEnabled);
            Assert.False(ShowsText(window, Reconnecting));
            Assert.Equal("Make it faster", FindInput(window)!.Text);
        });
    }

    [Fact]
    public Task List_ConnectionLost_OpensTheChatsItKnows()
    {
        return RunAsync(async (window, _, access, _) =>
        {
            Click(FindTab(window)!);
            await WaitForAsync(() => FindInput(window) is not null);
            Click(window, "Back to the list");
            await access.TurnOffAsync();
            await WaitForAsync(() => ShowsText(window, "Studio Mac cannot be reached"));
            Assert.False(Find(window, "Open a project")!.IsEnabled);

            Click(FindTab(window)!);

            Assert.True(ShowsChat(window));
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task TryAgain_Touched_ShowsThatItTries(bool isInChat, bool isOnGame)
    {
        return RunAsync(async (window, _, access, _) =>
        {
            if (isInChat)
            {
                Click(FindTab(window)!);
                await WaitForAsync(() => FindInput(window) is not null);
            }

            if (isOnGame)
            {
                Click(window, "Show the game");
            }

            await access.TurnOffAsync();
            await WaitForAsync(() => Find(window, "Try again") is not null);
            window.UpdateLayout();
            var button = Find(window, "Try again")!;
            Assert.True(button.Bounds.Height >= 44);
            var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;

            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);

            Assert.True(ShowsText(window, Reconnecting));
        });
    }

    [Fact]
    public Task Connection_BackWithinASecond_ShowsNothing()
    {
        return RunAsync(async (window, _, _, _) =>
        {
            var bar = window.GetLogicalDescendants().OfType<ConnectionBar>().Single(static bar => bar.GetLogicalAncestors().OfType<HomePage>().Any());
            var changes = 0;
            var sessions = _sessions;
            bar.LostChanged += () => changes++;
            var view = (MobileView)window.Content!;
            view.Leave();
            _time.Skip(TimeSpan.FromMinutes(1));

            view.Return();
            await WaitForAsync(() => Volatile.Read(ref _sessions) > sessions && Find(window, "Open a project")!.IsEnabled);

            Assert.Equal(0, changes);
        });
    }

    [Fact]
    public Task Drawn_AfterTheFirstFrame_IsRaised()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;

            await using (var computers = new RemoteComputers(data, "Phone", null, _time))
            {
                var isDrawn = false;
                var view = new MobileView(computers, data, _time);
                view.Drawn += () => isDrawn = true;
                var window = new Window { Width = 400, Height = 800, Content = view };
                window.Show();
                Assert.False(isDrawn);

                await WaitForAsync(() => isDrawn);
                window.Close();
            }

            Directory.Delete(data, recursive: true);
        });
    }

    [Fact]
    public Task Computers_MoreThanOne_AreShownOneAtATime()
    {
        return RunAsync(async (window, view, _, _) =>
        {
            var root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
            var context = SynchronizationContext.Current!;

            await using (var workspaces = new LocalWorkspaces([new TestAgent()], [new TestEngine()], static _ => null, root, TimeProvider.System))
            await using (var access = new RemoteAccess(root, "Work PC", new IPEndPoint(IPAddress.Loopback, FindFreePort()), static (_, _) => Task.FromResult(true), connection => RemoteSession.RunAsync(connection, workspaces, context), null, TimeProvider.System))
            {
                workspaces.Restore(Directory.CreateDirectory(Path.Combine(root, "Other")).FullName);
                await access.TurnOnAsync(TestContext.Current.CancellationToken);
                view.OpenLink(access.CreateLink().ToString());
                Click(window, "Connect");
                await WaitForAsync(() => Find(window, "Other") is not null);
                Assert.Null(FindTab(window));

                Click(window, "Work PC");
                Click(window, "Studio Mac");
                Assert.NotNull(FindTab(window));
                Assert.Null(Find(window, "Other"));

                Click(FindTab(window)!);
                view.GoBack();
                Assert.NotNull(FindTab(window));

                Click(window, "Studio Mac");
                Assert.NotNull(Find(window, "Work PC"));
                Assert.True(view.GoBack());
                Assert.Null(Find(window, "Work PC"));
            }

            Directory.Delete(root, recursive: true);
        });
    }

    [Fact]
    public Task Computer_ThatCannotBeReached_SaysWhyAndTriesAgain()
    {
        return RunAsync(async (window, _, access, _) =>
        {
            await access.TurnOffAsync();
            await WaitForAsync(() => Find(window, "Try again") is not null);
            Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(), static text => text.IsShown() && text.Text?.Contains("same Wi-Fi") == true);

            await access.TurnOnAsync(TestContext.Current.CancellationToken);
            Click(window, "Try again");

            await WaitForAsync(() => Find(window, "Open a project")!.IsEnabled);
            Assert.Null(Find(window, "Try again"));
        });
    }

    [Fact]
    public Task Remove_Computer_AsksFirst()
    {
        return RunAsync(async (window, _, _, _) =>
        {
            Click(window, "Studio Mac");
            Click(window, "More about Studio Mac");
            Assert.NotNull(FindTab(window));
            var remove = window.GetLogicalDescendants().OfType<Button>().Single(static button => button.Name == "ConfirmButton");
            Assert.Contains("danger", remove.Classes);
            Assert.DoesNotContain("accent", remove.Classes);

            Click(window, "Remove");

            await WaitForAsync(() => FindTab(window) is null);
            Assert.NotNull(Find(window, "Connect to your computer"));
        });
    }

    [Fact]
    public Task GoBack_WithMotion_ShowsTheChatUntilTheListIsThere()
    {
        return RunAsync(async (window, view, _, _) =>
        {
            Motion.SetCurrent(view, new Motion(TimeProvider.System, static () => true));
            Click(FindTab(window)!);
            Assert.True(ShowsChat(window));
            Assert.NotNull(FindHome(window));
            await WaitForFramesAsync(window, () => FindHome(window) is null);

            Assert.True(view.GoBack());

            Assert.True(ShowsChat(window));
            Assert.NotNull(FindHome(window));
            Assert.False(view.GoBack());
            await WaitForFramesAsync(window, () => !ShowsChat(window));
            Assert.NotNull(FindHome(window));
        });
    }

    [Fact]
    public Task GoBack_FromTheGameWithMotion_LeavesOnlyTheChat()
    {
        return RunAsync(async (window, view, _, _) =>
        {
            Motion.SetCurrent(view, new Motion(TimeProvider.System, static () => true));
            Click(FindTab(window)!);
            await WaitForFramesAsync(window, () => FindInput(window) is not null);
            Click(window.GetLogicalDescendants().OfType<Button>().Single(static button => button.Name == "GameButton" && button.IsShown()));
            await WaitForFramesAsync(window, () => !ShowsChat(window));

            view.GoBack();

            await WaitForFramesAsync(window, () => ShowsChat(window) && !ShowsGame(window));
            Assert.False(window.GetLogicalDescendants().OfType<Control>().Single(static control => control.Name == "Bar").IsVisible);
        });
    }

    [Fact]
    public Task CloseTab_WithMotion_GoesBackToTheList()
    {
        return RunAsync(async (window, view, _, workspaces) =>
        {
            Motion.SetCurrent(view, new Motion(TimeProvider.System, static () => true));
            Click(FindTab(window)!);
            await WaitForFramesAsync(window, () => FindHome(window) is null);

            await workspaces.CloseAsync(workspaces.All[0]);

            await WaitForFramesAsync(window, () => FindHome(window) is not null && !ShowsChat(window));
            Assert.Empty(window.GetLogicalDescendants().OfType<ChatPane>());
        });
    }

    [Fact]
    public Task Pages_OnPhone_StartAtTheSameEdge()
    {
        return RunAsync(async (window, view, _, _) =>
        {
            var home = window.GetLogicalDescendants().OfType<TextBlock>().Single(static text => text.Name == "ComputerText");
            Assert.Equal(20, FindLeft(home, window));

            view.OpenLink("canopy://pair?");
            Assert.Equal(20, FindLeft(Find(window, "Connect")!, window));
            Assert.Equal(12, FindLeft(Find(window, "Close")!, window));
            view.GoBack();

            Click(window, "Open a project");
            Assert.Equal(20, FindLeft(window.GetLogicalDescendants().OfType<TextBlock>().First(static text => text.Name == "ProjectsTitle" && text.IsShown()), window));
            Assert.Equal(12, FindLeft(Find(window, "Back")!, window));
            await Task.CompletedTask;
        });
    }

    [Fact]
    public Task Menu_OnPhone_OpensOverItsButton()
    {
        return RunAsync(async (window, _, _, _) =>
        {
            Click(FindTab(window)!);
            await WaitForAsync(() => FindInput(window) is not null);
            var corner = window.GetLogicalDescendants().OfType<Border>().Single(static border => border.Name == "Corner" && border.IsShown());
            var top = GetTop(window, "Corner");
            var menu = window.GetLogicalDescendants().OfType<ChatMenu>().Single(static menu => menu.IsShown());

            menu.Flyout!.ShowAt(menu);
            await WaitForFramesAsync(window, () => window.GetVisualDescendants().OfType<FlyoutPresenter>().Any(shown => shown.TranslatePoint(default, window) is { } place && place.Y == top));
            Assert.Equal(0, corner.Opacity);

            menu.Close();
            Assert.Equal(1, corner.Opacity);
        });
    }

    [Fact]
    public Task Menus_OnPhone_CoverTheirButtonAwayFromTheEdges()
    {
        return RunAsync(async (window, _, _, _) =>
        {
            Click(FindTab(window)!);
            await WaitForAsync(() => FindInput(window) is not null);
            FindInput(window)!.Focus();
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<ModeButton>().Any(static button => button.IsShown()));

            foreach (var button in window.GetLogicalDescendants().OfType<Button>().Where(static button => button.IsShown() && button.Flyout is GrowingFlyout).ToArray())
            {
                var covered = new Rect(button.TranslatePoint(default, window)!.Value, button.Bounds.Size);
                button.Flyout!.ShowAt(button);
                await WaitForFramesAsync(window, () => window.GetVisualDescendants().OfType<FlyoutPresenter>().SingleOrDefault() is { } menu
                    && menu.TranslatePoint(default, window) is { X: >= 12 } place
                    && place.X + menu.Bounds.Width <= window.ClientSize.Width - 12
                    && new Rect(place, menu.Bounds.Size).Contains(covered));
                button.Flyout.Hide();
                Assert.Equal(1, button.Opacity);
            }
        });
    }

    private static async Task<IHeadlessTouchPointer> DragAsync(Window window, Point from, Point to)
    {
        const int Steps = 10;
        var finger = window.TouchBegin(from);

        for (var step = 1; step <= Steps; step++)
        {
            await Task.Delay(8, TestContext.Current.CancellationToken);
            window.TouchMove(finger, from + ((to - from) * step / Steps));
        }

        return finger;
    }

    private static double FindLeft(Control control, Window window)
    {
        window.UpdateLayout();
        return control.TranslatePoint(default, window)!.Value.X;
    }

    private static HomePage? FindHome(Window window)
    {
        return window.GetLogicalDescendants().OfType<HomePage>().SingleOrDefault(static page => page.IsShown());
    }

    private static Task WaitForFramesAsync(Window window, Func<bool> condition)
    {
        return WaitForAsync(() =>
        {
            window.CaptureRenderedFrame();
            return condition();
        });
    }
}
