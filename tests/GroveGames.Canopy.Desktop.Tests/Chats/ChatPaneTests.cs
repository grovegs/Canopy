using System.Collections.Immutable;
using System.Diagnostics;
using System.Threading.Channels;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using GroveGames.Canopy.Desktop.Chats;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Desktop.Tests.Chats;

public sealed class ChatPaneTests
{
    private sealed class TestSession : IAgentSession
    {
        private readonly Channel<AgentEvent> _events;
        private readonly List<string> _calls;

        public ChannelReader<AgentEvent> Events => _events.Reader;
        public List<string> Calls => _calls;

        public TestSession()
        {
            _events = Channel.CreateUnbounded<AgentEvent>();
            _calls = [];
        }

        public void Raise(AgentEvent agentEvent)
        {
            _events.Writer.TryWrite(agentEvent);
        }

        public Task SendAsync(string text, CancellationToken cancellationToken)
        {
            _calls.Add("send " + text);
            return Task.CompletedTask;
        }

        public Task InterruptAsync(CancellationToken cancellationToken)
        {
            _calls.Add("interrupt");
            return Task.CompletedTask;
        }

        public Task AnswerAsync(string permissionId, AgentPermissionAnswer answer, CancellationToken cancellationToken)
        {
            _calls.Add($"{permissionId} {answer}");
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            _calls.Add("dispose");
            _events.Writer.TryComplete();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestAgent : IAgent
    {
        private readonly TestSession _session;
        private readonly List<string?> _resumed;
        private AgentStatus _status;

        public string Name => "Test";
        public string InstallHint => "install test";
        public ImmutableArray<AgentSignInMethod> SignInMethods => [new AgentSignInMethod("web", "Sign in here")];
        public TestSession Session => _session;
        public List<string?> Resumed => _resumed;

        public TestAgent(AgentStatus status)
        {
            _session = new TestSession();
            _resumed = [];
            _status = status;
        }

        public Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(_status);
        }

        public Task<bool> SignInAsync(string methodId, CancellationToken cancellationToken)
        {
            _status = AgentStatus.Ready;
            return Task.FromResult(true);
        }

        public Task<IAgentSession> StartAsync(AgentSessionOptions options, CancellationToken cancellationToken)
        {
            _resumed.Add(options.SessionId);
            return Task.FromResult<IAgentSession>(_session);
        }
    }

    private static Task RunAsync(AgentStatus status, Func<Window, TestAgent, Task> test)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;
            var agent = new TestAgent(status);
            await RunAsync(agent, data, test);
            Directory.Delete(data, recursive: true);
        });
    }

    private static async Task RunAsync(TestAgent agent, string data, Func<Window, TestAgent, Task> test)
    {
        await using var workspace = new LocalWorkspace(new Project("/game", data), agent, null, null, new GameSizes(data), TimeProvider.System);
        var window = new Window { Width = 700, Height = 700, Content = new ChatPane(workspace) };
        window.Show();
        workspace.Start();
        await test(window, agent);
        window.Close();
    }

    private static List<string> VisibleText(Window window)
    {
        return window.GetLogicalDescendants().OfType<TextBlock>()
            .Where(t => t.IsShown())
            .Select(t => t.Inlines is { Count: > 0 } ? t.Inlines.Text ?? string.Empty : t.Text ?? string.Empty)
            .ToList();
    }

    private static Button FindButton(Window window, string label)
    {
        return window.GetLogicalDescendants().OfType<Button>().Single(b => b.IsShown() && Equals(b.Content, label));
    }

    private static void Click(Window window, string label)
    {
        FindButton(window, label).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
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

    private static void Send(Window window, string text)
    {
        window.GetLogicalDescendants().OfType<TextBox>().Single().Focus();
        window.KeyTextInput(text);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
    }

    [Fact]
    public Task Start_NotInstalled_ShowsHowToInstall()
    {
        return RunAsync(AgentStatus.NotInstalled, (window, _) =>
        {
            Assert.Contains(VisibleText(window), t => t.Contains("install test"));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task SignIn_Succeeds_OpensTheChat()
    {
        return RunAsync(AgentStatus.SignedOut, async (window, _) =>
        {
            Click(window, "Sign in here");

            await WaitForAsync(() => VisibleText(window).Contains("Test  ·  game"));
        });
    }

    [Fact]
    public Task Enter_Text_SendsItAndShowsOnlyTheConversation()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Send(window, "daha yükseğe zıplasın");
            agent.Session.Raise(AgentEvent.ToolStarted("Reading Player.cs"));
            await WaitForAsync(() => VisibleText(window).Contains("Reading Player.cs…"));
            agent.Session.Raise(AgentEvent.TextReceived("It jumps "));
            agent.Session.Raise(AgentEvent.TextReceived("**higher**."));
            agent.Session.Raise(AgentEvent.MessageCompleted());
            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
            await WaitForAsync(() => VisibleText(window).Contains("It jumps higher."));

            var text = VisibleText(window);
            Assert.Equal(["send daha yükseğe zıplasın"], agent.Session.Calls);
            Assert.Contains("daha yükseğe zıplasın", text);
            Assert.DoesNotContain(text, t => t.Contains("Reading"));
        });
    }

    [Fact]
    public Task Permission_TwoRequests_AreAnsweredOneByOne()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Send(window, "go");
            agent.Session.Raise(AgentEvent.PermissionRequested("p1", "Run this command?", "rm x", true));
            agent.Session.Raise(AgentEvent.PermissionRequested("p2", "Edit a.cs?", "a.cs", false));
            await WaitForAsync(() => VisibleText(window).Contains("rm x"));

            Click(window, "Don't allow");
            await WaitForAsync(() => VisibleText(window).Contains("Edit a.cs?"));
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<Button>(), b => b.IsShown() && Equals(b.Content, "Always allow"));
            Click(window, "Allow");

            Assert.Equal(["send go", "p1 Deny", "p2 Allow"], agent.Session.Calls);
        });
    }

    [Fact]
    public Task Stop_WhileWorking_InterruptsAndKeepsTheChat()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Send(window, "go");
            Click(window, "Stop");
            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));

            await WaitForAsync(() => window.GetLogicalDescendants().OfType<Button>().Any(b => Equals(b.Content, "Send")));
            Assert.Equal(["send go", "interrupt"], agent.Session.Calls);
        });
    }

    [Fact]
    public Task SignInRequired_DuringAChat_GoesBackToSignIn()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Send(window, "go");
            agent.Session.Raise(AgentEvent.SignInRequired());

            await WaitForAsync(() => VisibleText(window).Contains("Sign in to Test"));
            Assert.Contains("dispose", agent.Session.Calls);
        });
    }

    [Fact]
    public Task Stopped_Unexpectedly_ShowsWhy()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Send(window, "go");
            agent.Session.Raise(AgentEvent.Stopped("it broke"));

            await WaitForAsync(() => VisibleText(window).Contains("it broke"));
            Assert.NotNull(FindButton(window, "Send"));
        });
    }

    [Fact]
    public Task Start_EarlierConversation_IsShownAndContinued()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;

            await RunAsync(new TestAgent(AgentStatus.Ready), data, async (window, agent) =>
            {
                Send(window, "jump higher");
                agent.Session.Raise(AgentEvent.SessionStarted("s1"));
                agent.Session.Raise(AgentEvent.TextReceived("It **does**."));
                agent.Session.Raise(AgentEvent.MessageCompleted());
                agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
                await WaitForAsync(() => VisibleText(window).Contains("It does.") && window.GetLogicalDescendants().OfType<Button>().Any(b => Equals(b.Content, "Send")));
            });

            await RunAsync(new TestAgent(AgentStatus.Ready), data, (window, agent) =>
            {
                Assert.Contains("jump higher", VisibleText(window));
                Assert.Contains("It does.", VisibleText(window));

                Send(window, "more");
                Assert.Equal(["s1"], agent.Resumed);
                return Task.CompletedTask;
            });

            await RunAsync(new TestAgent(AgentStatus.Ready), data, (window, agent) =>
            {
                Click(window, "New chat");
                Assert.DoesNotContain("jump higher", VisibleText(window));

                Send(window, "fresh");
                Assert.Equal([null], agent.Resumed);
                return Task.CompletedTask;
            });

            await RunAsync(new TestAgent(AgentStatus.Ready), data, (window, agent) =>
            {
                Click(window, "History");
                window.GetLogicalDescendants().OfType<Button>()
                    .Single(b => b.IsShown() && b.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == "jump higher"))
                    .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Assert.Contains("It does.", VisibleText(window));
                Assert.DoesNotContain("fresh", VisibleText(window));

                Send(window, "more");
                Assert.Equal(["s1"], agent.Resumed);
                return Task.CompletedTask;
            });

            Directory.Delete(data, recursive: true);
        });
    }

    [Fact]
    public Task Header_EmptyThenWorking_OffersOnlyWhatMakesSense()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<Button>(), b => b.IsShown() && (Equals(b.Content, "New chat") || Equals(b.Content, "History")));

            Send(window, "go");
            Assert.False(FindButton(window, "New chat").IsEnabled);

            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
            await WaitForAsync(() => FindButton(window, "New chat").IsEnabled);
        });
    }

    [Fact]
    public Task SessionLost_AfterResume_StartsFreshAndRepeatsTheMessage()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;
            new ChatLog(new Project("/game", data).ChatPath).SetSession("old");

            await RunAsync(new TestAgent(AgentStatus.Ready), data, async (window, agent) =>
            {
                Send(window, "go");
                agent.Session.Raise(AgentEvent.SessionLost());

                await WaitForAsync(() => agent.Session.Calls.Count(c => c == "send go") == 2);
                Assert.Equal(["old", null], agent.Resumed);
            });

            Directory.Delete(data, recursive: true);
        });
    }
}
