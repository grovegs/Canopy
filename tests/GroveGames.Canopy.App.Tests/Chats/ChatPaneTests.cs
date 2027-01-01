using System.Collections.Immutable;
using System.Diagnostics;
using System.Threading.Channels;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.Raw;
using Avalonia.LogicalTree;
using GroveGames.Canopy.App.Chats;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Tests.Chats;

public sealed class ChatPaneTests
{
    private sealed class TestSession : IAgentSession
    {
        private readonly Channel<AgentEvent> _events;
        private readonly List<string> _calls;
        private readonly Dictionary<string, string> _given;
        private bool _takesMessages;

        public ChannelReader<AgentEvent> Events => _events.Reader;
        public List<string> Calls => _calls;

        public TestSession()
        {
            _events = Channel.CreateUnbounded<AgentEvent>();
            _calls = [];
            _given = [];
        }

        public void TakeMessages()
        {
            _takesMessages = true;
        }

        public void Read(string text)
        {
            _given.Remove(text, out var id);
            Raise(AgentEvent.MessageTaken(id!));
        }

        public void Raise(AgentEvent agentEvent)
        {
            _events.Writer.TryWrite(agentEvent);
        }

        public Task SendAsync(string text, ImmutableArray<string> files, CancellationToken cancellationToken)
        {
            _calls.Add(string.Join(" + ", ["send " + text, .. files]));
            return Task.CompletedTask;
        }

        public Task<bool> GiveAsync(string id, string text, ImmutableArray<string> files, CancellationToken cancellationToken)
        {
            if (_takesMessages)
            {
                _calls.Add("give " + text);
                _given[text] = id;
            }

            return Task.FromResult(_takesMessages);
        }

        public Task<bool> TakeBackAsync(string id, CancellationToken cancellationToken)
        {
            var text = _given.FirstOrDefault(pair => pair.Value == id).Key;
            _calls.Add("take back " + text);
            return Task.FromResult(text is not null && _given.Remove(text));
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
        private readonly AgentUsage _usage;
        private readonly TestSession _session;
        private readonly List<string?> _resumed;
        private readonly List<string> _settings;
        private readonly string _name;
        private readonly AgentInstallResult _installResult;
        private readonly Queue<string?> _holders;
        private readonly List<string> _closed;
        private bool _isInstalled;
        private bool _canClose;
        private bool _locksChats;
        private string _chatVersion;
        private AgentStatus _status;

        public string Id => _name.ToLowerInvariant();
        public string Name => _name;
        public string Icon => "M1,8 H15";
        public string InstallCommand => "install test";
        public ImmutableArray<AgentSignInMethod> SignInMethods => [new AgentSignInMethod("web", "Sign in here")];
        public bool LocksChats => _locksChats;
        public AgentUsage Usage => _usage;
        public TestSession Session => _session;
        public List<string?> Resumed => _resumed;
        public List<string> Settings => _settings;
        public Queue<string?> Holders => _holders;
        public List<string> Closed => _closed;

        public TestAgent(AgentStatus status, string name = "Test", bool isInstalled = true, AgentInstallResult installResult = AgentInstallResult.Installed)
        {
            _usage = new AgentUsage();
            _name = name;
            _isInstalled = isInstalled;
            _installResult = installResult;
            _session = new TestSession();
            _resumed = [];
            _settings = [];
            _holders = [];
            _closed = [];
            _canClose = true;
            _locksChats = true;
            _chatVersion = "1";
            _status = status;
        }

        public void WriteElsewhere()
        {
            _chatVersion += "1";
        }

        public void ShareChats()
        {
            _locksChats = false;
        }

        public void RefuseToClose()
        {
            _canClose = false;
        }

        public string GetChatVersion(string sessionId)
        {
            return _chatVersion;
        }

        public Task<string?> FindHolderAsync(string sessionId, CancellationToken cancellationToken)
        {
            return Task.FromResult(_holders.TryDequeue(out var holder) ? holder : null);
        }

        public Task<bool> CloseHolderAsync(string sessionId, string holder, CancellationToken cancellationToken)
        {
            _closed.Add($"{holder} {sessionId}");
            return Task.FromResult(_canClose);
        }

        public Task<bool> IsInstalledAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(_isInstalled);
        }

        public Task<AgentInstallResult> InstallAsync(CancellationToken cancellationToken)
        {
            _isInstalled = _installResult == AgentInstallResult.Installed;
            _status = AgentStatus.Ready;
            return Task.FromResult(_installResult);
        }

        public Task<AgentStatus> GetStatusAsync(string directory, CancellationToken cancellationToken)
        {
            return Task.FromResult(_status);
        }

        public Task<bool> SignInAsync(string methodId, CancellationToken cancellationToken)
        {
            _status = AgentStatus.Ready;
            return Task.FromResult(true);
        }

        public Task<AgentFeatures> GetFeaturesAsync(string directory, ImmutableArray<AgentSetting> chosen, CancellationToken cancellationToken)
        {
            var value = chosen.FirstOrDefault(static setting => setting.Id == "model").Value;
            var mode = chosen.FirstOrDefault(static setting => setting.Id == "mode").Value;
            return Task.FromResult(new AgentFeatures([new AgentOption("model", "Model", value.Length > 0 ? value : "big", [new AgentChoice("big", "Big 1", "Thinks long"), new AgentChoice("small", "Small 1", string.Empty)]), new AgentOption("mode", "Mode", mode.Length > 0 ? mode : "manual", [new AgentChoice("manual", "Ask first", "Asks before each change"), new AgentChoice("auto", "Auto", "Asks only when it is risky")])], [new AgentCommand("compact", "Make room"), new AgentCommand("context", "Show what is used")]));
        }

        public Task<IAgentSession> StartAsync(AgentSessionOptions options, CancellationToken cancellationToken)
        {
            _resumed.Add(options.SessionId);
            _settings.Add(string.Join(" ", options.Settings.Select(static setting => $"{setting.Id}={setting.Value}")));
            return Task.FromResult<IAgentSession>(_session);
        }
    }

    private sealed class TestSlowWorkspace : IWorkspace
    {
        private readonly WorkspaceInfo _info;
        private readonly TaskCompletionSource<bool> _asked;
        private readonly TaskCompletionSource<string?> _added;
        private readonly TaskCompletionSource<ImmutableArray<SavedChat>> _saved;
        private WorkspaceState _state;

        public WorkspaceInfo Info => _info;
        public WorkspaceState State => _state;
        public IReadOnlyList<ChatMessage> Messages => [];
        public TaskCompletionSource<bool> Asked => _asked;
        public TaskCompletionSource<string?> Added => _added;
        public TaskCompletionSource<ImmutableArray<SavedChat>> Saved => _saved;

        public event Action? StateChanged;
        public event Action<int>? MessagesChanged { add { } remove { } }

        public TestSlowWorkspace()
        {
            _info = new WorkspaceInfo(1, "Game", "/game", string.Empty, string.Empty, isWorktree: true);
            _state = CreateState(false, null, []);
            _asked = new TaskCompletionSource<bool>();
            _added = new TaskCompletionSource<string?>();
            _saved = new TaskCompletionSource<ImmutableArray<SavedChat>>();
        }

        public void Show(bool isWorking, WorkspacePermission? permission, ImmutableArray<WaitingMessage> queue)
        {
            _state = CreateState(isWorking, permission, queue);
            StateChanged?.Invoke();
        }

        public void ShowBranch(string branch, string repository = "", ImmutableArray<AgentOption> options = default)
        {
            _state = CreateState(false, null, [], branch, repository, options);
            StateChanged?.Invoke();
        }

        private static WorkspaceState CreateState(bool isWorking, WorkspacePermission? permission, ImmutableArray<WaitingMessage> queue, string branch = "", string repository = "", ImmutableArray<AgentOption> options = default)
        {
            return new WorkspaceState("Game", branch, true, isWorking, false, false, true, false, isWorking ? "Thinking…" : string.Empty, "Test", "M1,8 H15", default, null, new WorkspaceNotice(string.Empty, string.Empty, []), permission, null, options, queue, default, repository);
        }

        public IGameStream? OpenGame()
        {
            return null;
        }

        public Task<bool> AskAsync(string text, ImmutableArray<string> files = default, int place = 0)
        {
            return _asked.Task;
        }

        public Task<string?> AddFileAsync(string path, CancellationToken cancellationToken)
        {
            return _added.Task;
        }

        public Task<ImmutableArray<AgentCommand>> GetCommandsAsync()
        {
            return Task.FromResult<ImmutableArray<AgentCommand>>([]);
        }

        public Task<ImmutableArray<string>> FindFilesAsync(string text)
        {
            return Task.FromResult<ImmutableArray<string>>([]);
        }

        public Task<bool> TakeBackAsync(int id)
        {
            return Task.FromResult(false);
        }

        public Task<ImmutableArray<SavedChat>> GetSavedAsync()
        {
            return _saved.Task;
        }

        public Task<byte[]?> ReadIconAsync()
        {
            return Task.FromResult<byte[]?>(null);
        }

        public void Resize(GameSize size)
        {
        }

        public void Start()
        {
        }

        public void Choose(string optionId, string value)
        {
        }

        public void Interrupt()
        {
        }

        public void SendNow()
        {
        }

        public void Run(int actionId)
        {
        }

        public void Answer(string permissionId, AgentPermissionAnswer answer)
        {
        }

        public void Rename(string name)
        {
        }

        public void StartNew()
        {
        }

        public void OpenSaved(string chatId)
        {
        }
    }

    private static Task RunSlowAsync(Func<Window, TestSlowWorkspace, Task> test)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var workspace = new TestSlowWorkspace();
            var window = new Window { Width = 400, Height = 700, Content = new ChatPane(workspace) };
            window.Show();
            await test(window, workspace);
            window.Close();
        });
    }

    private static string[] OpenWaiting(Window window, int index)
    {
        return [.. FindRows(window, index).Select(static row => row.Label)];
    }

    private static void ClickWaiting(Window window, int index, string label)
    {
        FindRows(window, index).Single(row => row.Label == label).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    private static IEnumerable<CommandRow> FindRows(Window window, int index)
    {
        window.UpdateLayout();
        var bubble = window.GetLogicalDescendants().OfType<WaitingBubble>().ElementAt(index);
        bubble.Flyout!.Hide();
        bubble.Flyout.ShowAt(bubble);
        return ((Panel)((Flyout)bubble.Flyout).Content!).Children.OfType<CommandRow>();
    }

    private static string[] GetWaiting(Window window)
    {
        return [.. window.GetLogicalDescendants().OfType<WaitingBubble>().Select(static row => row.Message.Text)];
    }

    private static Task RunWithWaitingAsync(bool takesMessages, Func<Window, TestAgent, TextBox, Task> test)
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<TextBox>().Any(static box => box.IsShown()));
            var input = window.GetLogicalDescendants().OfType<TextBox>().Single();
            input.Text = "first";
            Click(window, "Send");
            await WaitForAsync(() => agent.Session.Calls.Count == 1);

            if (takesMessages)
            {
                agent.Session.TakeMessages();
            }

            input.Text = "second";
            Click(window, "Send");
            input.Text = "third";
            Click(window, "Send");
            await WaitForAsync(() => GetWaiting(window) is ["second", "third"]);
            await test(window, agent, input);
        });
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

    private static Task RunAsync(TestAgent agent, string data, Func<Window, TestAgent, Task> test)
    {
        return RunAsync([agent], data, window => test(window, agent));
    }

    private static async Task RunAsync(ImmutableArray<IAgent> agents, string data, Func<Window, Task> test)
    {
        await using var workspace = new LocalWorkspace(new Project("/game", data), agents, null, null, new GameSizes(data), TimeProvider.System);
        var window = new Window { Width = 700, Height = 700, Content = new ChatPane(workspace) };
        window.Show();
        workspace.Start();
        await test(window);
        window.Close();
    }

    private static void ClickIcon(Window window, string text)
    {
        window.GetLogicalDescendants().OfType<Button>()
            .First(button => button.IsShown() && button.GetLogicalDescendants().OfType<TextBlock>().Any(block => block.Text == text))
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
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
        return window.GetLogicalDescendants().OfType<Button>().Single(b => b.IsShown() && (Equals(b.Content, label) || AutomationProperties.GetName(b) == label));
    }

    private static void Click(Window window, string label)
    {
        FindButton(window, label).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    private static Button FindMenuItem(Window window, string label)
    {
        var menu = window.GetLogicalDescendants().OfType<ChatMenu>().Single(menu => menu.IsShown());

        menu.Close();
        menu.Flyout!.ShowAt(menu);
        return ((Control)((Flyout)menu.Flyout).Content!).GetLogicalDescendants().OfType<Button>().Single(button => button.GetLogicalDescendants().OfType<TextBlock>().Any(text => text.Text == label));
    }

    private static void ClickMenuItem(Window window, string label)
    {
        FindMenuItem(window, label).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    private static async Task DropAsync(Window window, string path)
    {
        var item = new DataTransferItem();
        item.SetFile(await window.StorageProvider.TryGetFileFromPathAsync(new Uri(path)) ?? throw new FileNotFoundException(path));
        var data = new DataTransfer();
        data.Add(item);
        window.UpdateLayout();
        var pane = window.GetLogicalDescendants().OfType<ChatPane>().Single(pane => pane.IsShown());
        var point = pane.TranslatePoint(new Point(pane.Bounds.Width / 2, pane.Bounds.Height / 2), window)!.Value;
        window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Copy);
    }

    private static string[] GetMenuText(Button button)
    {
        return [.. ((Control)((Flyout)button.Flyout!).Content!).GetLogicalDescendants().OfType<TextBlock>().Select(static text => text.Text ?? string.Empty)];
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

    private static bool IsAtEnd(ScrollViewer scroller)
    {
        return Math.Abs(scroller.Offset.Y + scroller.Viewport.Height - scroller.Extent.Height) < 1;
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
    public Task Install_Succeeds_OpensTheChat()
    {
        return RunAsync(AgentStatus.NotInstalled, async (window, _) =>
        {
            Click(window, "Install Test");

            await WaitForAsync(() => window.GetLogicalDescendants().OfType<TextBox>().Single().IsShown());
        });
    }

    [Theory]
    [InlineData(AgentInstallResult.Failed, "internet")]
    [InlineData(AgentInstallResult.NeedsNode, "nodejs.org")]
    public Task Install_Fails_SaysWhatHelpsAndOffersItAgain(AgentInstallResult result, string help)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;

            await RunAsync([new TestAgent(AgentStatus.NotInstalled, "One", isInstalled: false, installResult: result), new TestAgent(AgentStatus.NotInstalled, "Two", isInstalled: false)], data, async window =>
            {
                ClickIcon(window, "One");
                Click(window, "Install One");
                await WaitForAsync(() => VisibleText(window).Contains("One could not be installed"));

                Assert.Contains(VisibleText(window), text => text.Contains(help) && text.Contains("install test"));
                Click(window, "Install One");
            });

            Directory.Delete(data, recursive: true);
        });
    }

    [Fact]
    public Task Start_SeveralAgents_ListsThemByNameAndAllAlike()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;

            await RunAsync([new TestAgent(AgentStatus.Ready, "Two"), new TestAgent(AgentStatus.Ready, "One")], data, window =>
            {
                var choices = window.GetLogicalDescendants().OfType<Button>().Where(static button => button.IsShown() && button.GetLogicalDescendants().OfType<TextBlock>().Any(static block => block.Text is "One" or "Two")).ToArray();

                Assert.Equal(["One", "Two"], choices.Select(static button => button.GetLogicalDescendants().OfType<TextBlock>().Single().Text));
                Assert.DoesNotContain(choices, static button => button.Classes.Contains("accent"));
                return Task.CompletedTask;
            });

            Directory.Delete(data, recursive: true);
        });
    }

    [Fact]
    public Task SignIn_Succeeds_OpensTheChat()
    {
        return RunAsync(AgentStatus.SignedOut, async (window, _) =>
        {
            Click(window, "Sign in here");

            await WaitForAsync(() => window.GetLogicalDescendants().OfType<TextBox>().Single().IsShown());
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
    public Task Resize_AtTheEnd_KeepsTheLastMessageInSight()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Send(window, "go");
            agent.Session.Raise(AgentEvent.TextReceived(string.Join("\n\n", Enumerable.Range(0, 60).Select(static i => $"Line {i}"))));
            agent.Session.Raise(AgentEvent.MessageCompleted());
            var scroller = window.GetLogicalDescendants().OfType<ScrollViewer>().First(static s => s.Name == "Scroller");
            await WaitForAsync(() => scroller.Offset.Y > 0 && IsAtEnd(scroller));

            window.Height = 400;

            await WaitForAsync(() => scroller.Viewport.Height < 350 && IsAtEnd(scroller));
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

            await WaitForAsync(() => window.GetLogicalDescendants().OfType<Button>().Any(b => AutomationProperties.GetName(b) == "Stop" && !b.IsShown()));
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
                await WaitForAsync(() => VisibleText(window).Contains("It does.") && window.GetLogicalDescendants().OfType<Button>().Any(b => AutomationProperties.GetName(b) == "Stop" && !b.IsShown()));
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
                ClickMenuItem(window, "New chat");
                Assert.DoesNotContain("jump higher", VisibleText(window));

                Send(window, "fresh");
                Assert.Equal([null], agent.Resumed);
                return Task.CompletedTask;
            });

            await RunAsync(new TestAgent(AgentStatus.Ready), data, (window, agent) =>
            {
                ClickMenuItem(window, "History");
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
    public Task Start_SeveralAgents_AsksOnceForEveryConversation()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;
            ImmutableArray<IAgent> agents = [new TestAgent(AgentStatus.Ready, "One"), new TestAgent(AgentStatus.Ready, "Two"), new TestAgent(AgentStatus.Ready, "Three", isInstalled: false)];

            await RunAsync(agents, data, async window =>
            {
                Assert.Contains("Which agent do you want to use?", VisibleText(window));
                Assert.DoesNotContain("Three", VisibleText(window));

                ClickIcon(window, "Two");
                Send(window, "hello two");
                ((TestAgent)agents[1]).Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
                await WaitForAsync(() => FindMenuItem(window, "New chat").IsEnabled);

                ClickMenuItem(window, "New chat");
                ClickIcon(window, "One");
                Send(window, "hello one");
                ((TestAgent)agents[0]).Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
                await WaitForAsync(() => FindMenuItem(window, "New chat").IsEnabled);
            });

            await RunAsync(agents, data, window =>
            {
                Assert.Contains("hello one", VisibleText(window));

                ClickMenuItem(window, "New chat");
                Assert.Contains("Which agent do you want to use?", VisibleText(window));
                ClickMenuItem(window, "History");
                ClickIcon(window, "hello two");

                Assert.Contains("hello two", VisibleText(window));
                Assert.Equal("Two", AutomationProperties.GetName(window.GetLogicalDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(static path => path.Name == "AgentIcon")));
                return Task.CompletedTask;
            });

            Directory.Delete(data, recursive: true);
        });
    }

    [Fact]
    public Task Start_NoAgentInstalled_ShowsHowToInstallTheChosenOne()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;

            await RunAsync([new TestAgent(AgentStatus.NotInstalled, "One", isInstalled: false), new TestAgent(AgentStatus.NotInstalled, "Two", isInstalled: false)], data, window =>
            {
                ClickIcon(window, "Two");
                Assert.Contains("Two is not on this computer yet", VisibleText(window));

                Click(window, "Choose another agent");
                Assert.Contains("Which agent do you want to use?", VisibleText(window));
                return Task.CompletedTask;
            });

            Directory.Delete(data, recursive: true);
        });
    }

    [Fact]
    public Task Start_OnlyAgentIsBroken_SaysSoAndOffersTheOthers()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;

            await RunAsync([new TestAgent(AgentStatus.NotInstalled, "One"), new TestAgent(AgentStatus.NotInstalled, "Two", isInstalled: false)], data, window =>
            {
                Assert.Contains("One is installed but does not start", VisibleText(window));

                Click(window, "Choose another agent");
                ClickIcon(window, "Two");
                Assert.Contains("Two is not on this computer yet", VisibleText(window));
                return Task.CompletedTask;
            });

            Directory.Delete(data, recursive: true);
        });
    }

    [Fact]
    public Task Menu_EmptyThenWorking_OffersOnlyWhatMakesSense()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Assert.False(FindMenuItem(window, "New chat").IsEnabled);
            Assert.False(FindMenuItem(window, "History").IsEnabled);

            Send(window, "go");
            Assert.False(FindMenuItem(window, "New chat").IsEnabled);

            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
            await WaitForAsync(() => FindMenuItem(window, "New chat").IsEnabled);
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

    [Fact]
    public Task Files_DroppedAndRemoved_GoWithTheNextMessageOnly()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            var folder = Directory.CreateTempSubdirectory("canopy-test-").FullName;
            var hero = Path.Combine(folder, "hero.png");
            var enemy = Path.Combine(folder, "enemy.png");
            await File.WriteAllTextAsync(hero, "hero");
            await File.WriteAllTextAsync(enemy, "enemy");
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<TextBox>().Single().IsShown());

            await DropAsync(window, hero);
            await DropAsync(window, enemy);
            await WaitForAsync(() => VisibleText(window).Contains("enemy.png"));
            window.GetLogicalDescendants().OfType<AttachedFile>().Last().GetLogicalDescendants().OfType<Button>().Single().RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            window.GetLogicalDescendants().OfType<TextBox>().Single().Text = "use this";
            Click(window, "Send");

            await WaitForAsync(() => agent.Session.Calls.Count == 1);
            Assert.Equal($"send use this + {hero}", agent.Session.Calls[0]);
            Assert.Contains("use this\n\nFiles: hero.png", VisibleText(window));
            Assert.Empty(window.GetLogicalDescendants().OfType<AttachedFile>());
            Directory.Delete(folder, recursive: true);
        });
    }

    [Fact]
    public Task Paste_Text_StillGoesIntoTheMessage()
    {
        return RunAsync(AgentStatus.Ready, async (window, _) =>
        {
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<TextBox>().Any(static box => box.IsShown()));
            var input = window.GetLogicalDescendants().OfType<TextBox>().Single();
            await window.Clipboard!.SetTextAsync("first\nsecond");

            input.Paste();

            await WaitForAsync(() => input.Text?.Contains("second") == true);
            Assert.Equal("first\nsecond", input.Text!.ReplaceLineEndings("\n"));
        });
    }

    [Fact]
    public Task Input_LongText_GrowsButLeavesTheConversationInSight()
    {
        return RunAsync(AgentStatus.Ready, async (window, _) =>
        {
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<TextBox>().Any(static box => box.IsShown()));
            var input = window.GetLogicalDescendants().OfType<TextBox>().Single();

            input.Text = string.Join('\n', Enumerable.Repeat("one more line", 100));
            window.UpdateLayout();

            Assert.Equal(280, input.Bounds.Height, 1.0);
        });
    }

    [Fact]
    public Task Send_WhileTheAgentWorks_WaitsAndGoesOutAfterwards()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<TextBox>().Any(static box => box.IsShown()));
            var input = window.GetLogicalDescendants().OfType<TextBox>().Single();
            input.Text = "first";
            Click(window, "Send");
            await WaitForAsync(() => agent.Session.Calls.Count == 1);

            input.Text = "second";
            Click(window, "Send");
            input.Text = "third";
            Click(window, "Send");
            await WaitForAsync(() => GetWaiting(window) is ["second", "third"]);
            Assert.Single(agent.Session.Calls);
            agent.Session.Raise(AgentEvent.TextReceived("Done with one."));
            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));

            await WaitForAsync(() => agent.Session.Calls.Count == 2);
            Assert.Equal("send second\n\nthird", agent.Session.Calls[1]);
            var shown = VisibleText(window);
            Assert.True(shown.IndexOf("Done with one.") < shown.IndexOf("second"));
            Assert.DoesNotContain(shown, static text => text.Contains("waiting", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public Task SendNow_WaitingMessage_StopsTheAgentAndGoesOut()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Send(window, "first");
            await WaitForAsync(() => agent.Session.Calls.Count == 1);
            Send(window, "second");
            await WaitForAsync(() => VisibleText(window).Contains("Waiting"));

            ClickWaiting(window, 0, "Send now");
            await WaitForAsync(() => agent.Session.Calls.Count == 2);
            Assert.Equal("interrupt", agent.Session.Calls[1]);
            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));

            await WaitForAsync(() => agent.Session.Calls.Count == 3);
            Assert.Equal("send second", agent.Session.Calls[2]);
        });
    }

    [Fact]
    public Task SendNow_Twice_StopsTheAgentOnce()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            agent.Session.TakeMessages();
            Send(window, "first");
            await WaitForAsync(() => agent.Session.Calls.Count == 1);
            Send(window, "second");
            await WaitForAsync(() => agent.Session.Calls is [_, "give second"]);

            ClickWaiting(window, 0, "Send now");
            ClickWaiting(window, 0, "Send now");
            agent.Session.Raise(AgentEvent.TextReceived("Half done."));
            agent.Session.Raise(AgentEvent.MessageCompleted());
            agent.Session.Raise(AgentEvent.TurnInterrupted());
            await WaitForAsync(() => VisibleText(window).Contains("Half done."));
            ClickWaiting(window, 0, "Send now");
            agent.Session.Read("second");

            await WaitForAsync(() => GetWaiting(window).Length == 0);
            Assert.Equal(["send first", "give second", "interrupt"], agent.Session.Calls);
            Assert.Contains("Thinking…", VisibleText(window));
        });
    }

    [Fact]
    public Task SendNow_MessageReadBeforeTheStop_GoesOutAgain()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            agent.Session.TakeMessages();
            Send(window, "first");
            await WaitForAsync(() => agent.Session.Calls.Count == 1);
            Send(window, "second");
            await WaitForAsync(() => agent.Session.Calls is [_, "give second"]);

            ClickWaiting(window, 0, "Send now");
            agent.Session.Read("second");
            agent.Session.Raise(AgentEvent.TurnInterrupted());

            await WaitForAsync(() => agent.Session.Calls.Count == 4);
            Assert.Equal(["send first", "give second", "interrupt", "send second"], agent.Session.Calls);
            var shown = VisibleText(window);
            Assert.Equal(shown.IndexOf("second"), shown.LastIndexOf("second"));
        });
    }

    [Fact]
    public Task Stop_AfterSendNow_LeavesTheAgentStopped()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            agent.Session.TakeMessages();
            Send(window, "first");
            await WaitForAsync(() => agent.Session.Calls.Count == 1);
            Send(window, "second");
            await WaitForAsync(() => agent.Session.Calls is [_, "give second"]);

            ClickWaiting(window, 0, "Send now");
            agent.Session.Read("second");
            await WaitForAsync(() => GetWaiting(window).Length == 0);
            window.GetLogicalDescendants().OfType<Button>().Single(static button => button.Name == "StopButton").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            agent.Session.Raise(AgentEvent.TurnInterrupted());

            await WaitForAsync(() => !VisibleText(window).Contains("Stopping…"));
            Assert.Equal(["send first", "give second", "interrupt", "interrupt"], agent.Session.Calls);
        });
    }

    [Fact]
    public Task Permission_AfterAScrolledOne_ShowsItsStart()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Send(window, "go");
            await WaitForAsync(() => agent.Session.Calls.Count == 1);
            agent.Session.Raise(AgentEvent.PermissionRequested("1", "Run this command?", string.Join('\n', Enumerable.Repeat("first", 60)), true));
            await WaitForAsync(() => VisibleText(window).Contains("Run this command?"));
            window.UpdateLayout();
            var text = window.GetLogicalDescendants().OfType<SelectableTextBlock>().Single(static block => block.Name == "PermissionText");
            var scroll = text.GetLogicalAncestors().OfType<ScrollViewer>().First();
            scroll.ScrollToEnd();
            window.UpdateLayout();
            var offset = scroll.Offset.Y;
            Assert.True(offset > 0);

            agent.Session.Raise(AgentEvent.ToolStarted("Reading"));
            await WaitForAsync(() => VisibleText(window).Contains("Reading…"));
            window.UpdateLayout();
            Assert.Equal(offset, scroll.Offset.Y);

            Click(window, "Allow");
            agent.Session.Raise(AgentEvent.PermissionRequested("2", "Run this command?", "\n" + string.Join('\n', Enumerable.Repeat("second", 60)) + "\n\n", true));
            await WaitForAsync(() => text.Text?.StartsWith("second", StringComparison.Ordinal) == true);
            window.UpdateLayout();

            Assert.Equal(0, scroll.Offset.Y);
            Assert.EndsWith("second", text.Text);
        });
    }

    [Fact]
    public Task Permission_WithoutDetails_SaysSo()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Send(window, "go");
            await WaitForAsync(() => agent.Session.Calls.Count == 1);

            agent.Session.Raise(AgentEvent.PermissionRequested("1", "Run this command?", " \n", true));

            await WaitForAsync(() => VisibleText(window).Contains("Test did not say what exactly it wants to do."));
        });
    }

    [Fact]
    public Task SendNow_NothingWaits_DoesNotStopTheAgent()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;
            var agent = new TestAgent(AgentStatus.Ready);
            await using (var workspace = new LocalWorkspace(new Project("/game", data), [agent], null, null, new GameSizes(data), TimeProvider.System))
            {
                workspace.Start();
                await WaitForAsync(() => workspace.State.Agent is null);
                await workspace.AskAsync("first", []);
                await WaitForAsync(() => agent.Session.Calls.Count == 1);

                workspace.SendNow();

                Assert.Single(agent.Session.Calls);
            }

            Directory.Delete(data, recursive: true);
        });
    }

    [Fact]
    public Task Stopped_WhileAMessageWaits_StartsAgainAndSendsIt()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Send(window, "first");
            await WaitForAsync(() => agent.Session.Calls.Count == 1);
            Send(window, "second");
            await WaitForAsync(() => VisibleText(window).Contains("Waiting"));

            agent.Session.Raise(AgentEvent.Stopped(string.Empty));

            await WaitForAsync(() => agent.Session.Calls.Contains("send second"));
            Assert.Equal(["send first", "dispose", "send second"], agent.Session.Calls);
            Assert.Equal(2, agent.Resumed.Count);
            Assert.Contains("Test stopped and starts again.", VisibleText(window));
            Assert.DoesNotContain("Next", VisibleText(window));
        });
    }

    private static async Task HoldAsync(Window window, TestAgent agent, params string?[] holders)
    {
        foreach (var holder in holders)
        {
            agent.Holders.Enqueue(holder);
        }

        Send(window, "first");
        await WaitForAsync(() => agent.Session.Calls.Count == 1);
        agent.Session.Raise(AgentEvent.SessionStarted("7"));
        agent.Session.Raise(AgentEvent.SessionInUse());
        await WaitForAsync(() => VisibleText(window).Any(static text => text.Contains("has this chat open")));
    }

    [Fact]
    public Task SessionInUse_UserClosesTheProgram_SendsTheMessageAgain()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            await HoldAsync(window, agent, "ChatGPT");
            Assert.Empty(agent.Closed);

            Click(window, "Close ChatGPT");

            await WaitForAsync(() => agent.Session.Calls.Count == 3);
            Assert.Equal(["send first", "dispose", "send first"], agent.Session.Calls);
            Assert.Equal(["ChatGPT 7"], agent.Closed);
            Assert.Equal([null, "7"], agent.Resumed);
            Assert.DoesNotContain(VisibleText(window), static text => text.Contains("has this chat open"));
        });
    }

    [Fact]
    public Task SessionInUse_ProgramStaysOpen_AsksAgain()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            agent.RefuseToClose();
            await HoldAsync(window, agent, "ChatGPT");

            Click(window, "Close ChatGPT");

            await WaitForAsync(() => VisibleText(window).Contains("ChatGPT is still open"));
            Assert.Equal(["send first", "dispose"], agent.Session.Calls);
        });
    }

    [Fact]
    public Task SessionInUse_NotNow_LeavesTheProgramAlone()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            await HoldAsync(window, agent, "ChatGPT");

            Click(window, "Not now");

            await WaitForAsync(() => VisibleText(window).Contains("Your last message was not sent."));
            Assert.Empty(agent.Closed);
            Assert.Equal(["send first", "dispose"], agent.Session.Calls);
        });
    }

    [Fact]
    public Task SessionInUse_ProgramIsUnknown_OffersToTryAgain()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            await HoldAsync(window, agent, [null]);

            Click(window, "Try again");

            await WaitForAsync(() => agent.Session.Calls.Count == 3);
        });
    }

    private static async Task OpenElsewhereAsync(Window window, TestAgent agent)
    {
        await AnswerFirstAsync(window, agent);
        agent.Holders.Enqueue("Terminal");
        Send(window, "second");
        await WaitForAsync(() => VisibleText(window).Any(static text => text.Contains("has this chat open")));
    }

    private static async Task AnswerFirstAsync(Window window, TestAgent agent)
    {
        agent.ShareChats();
        Send(window, "first");
        await WaitForAsync(() => agent.Session.Calls.Count == 1);
        agent.Session.Raise(AgentEvent.SessionStarted("7"));
        agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
        await WaitForAsync(() => window.GetLogicalDescendants().OfType<Button>().Any(b => AutomationProperties.GetName(b) == "Stop" && !b.IsShown()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Send_AnotherProgramWroteInTheMeantime_ReadsTheChatAgain(bool isWritten)
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            await AnswerFirstAsync(window, agent);

            if (isWritten)
            {
                agent.WriteElsewhere();
            }

            Send(window, "second");

            await WaitForAsync(() => agent.Session.Calls.Contains("send second"));
            Assert.Equal(isWritten ? ["send first", "dispose", "send second"] : ["send first", "send second"], agent.Session.Calls);
            Assert.Equal(isWritten ? [null, "7"] : new string?[] { null }, agent.Resumed);
        });
    }

    [Fact]
    public Task Send_ChatIsOpenElsewhere_AsksBeforeItSends()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            await OpenElsewhereAsync(window, agent);
            Assert.Equal(["send first", "dispose"], agent.Session.Calls);
            Assert.Contains(VisibleText(window), static text => text.Contains("remembers only the messages of one"));

            Click(window, "Close Terminal");

            await WaitForAsync(() => agent.Session.Calls.Count == 3);
            Assert.Equal("send second", agent.Session.Calls[^1]);
            Assert.Equal(["Terminal 7"], agent.Closed);
        });
    }

    [Fact]
    public Task Send_UserContinuesAnyway_DoesNotAskAgainForTheSameProgram()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            await OpenElsewhereAsync(window, agent);
            agent.Holders.Enqueue("Terminal");

            Click(window, "Continue here anyway");

            await WaitForAsync(() => agent.Session.Calls.Count == 3);
            Assert.Equal("send second", agent.Session.Calls[^1]);
            Assert.Empty(agent.Closed);
            Assert.Empty(agent.Holders);
        });
    }

    [Fact]
    public Task Edit_Cancelled_PutsTheMessageAndTheDraftBack()
    {
        return RunWithWaitingAsync(false, async (window, agent, input) =>
        {
            input.Text = "a draft";

            ClickWaiting(window, 0, "Edit");
            await WaitForAsync(() => input.Text == "second");
            Assert.Equal(["third"], GetWaiting(window));
            input.Text = "something else";
            Click(window, "Cancel");
            await WaitForAsync(() => input.Text == "a draft");

            Assert.Equal(["second", "third"], GetWaiting(window));
            Assert.DoesNotContain("Editing a waiting message", VisibleText(window));
            Assert.Single(agent.Session.Calls);
        });
    }

    [Fact]
    public Task Edit_Sent_KeepsThePlaceAndBringsTheDraftBack()
    {
        return RunWithWaitingAsync(false, async (window, agent, input) =>
        {
            input.Text = "a draft";

            ClickWaiting(window, 0, "Edit");
            await WaitForAsync(() => input.Text == "second");
            input.Text = "second, but better";
            Click(window, "Send");
            await WaitForAsync(() => input.Text == "a draft");

            Assert.Equal(["second, but better", "third"], GetWaiting(window));
        });
    }

    [Fact]
    public Task Edit_TurnEndsMeanwhile_SendsOnlyWhatStillWaits()
    {
        return RunWithWaitingAsync(false, async (window, agent, input) =>
        {
            ClickWaiting(window, 0, "Edit");
            await WaitForAsync(() => input.Text == "second");

            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));

            await WaitForAsync(() => agent.Session.Calls.Count == 2);
            Assert.Equal("send third", agent.Session.Calls[1]);
            Assert.Equal("second", input.Text);
        });
    }

    [Fact]
    public Task SendNow_SeveralMessagesWait_StopsTheAgentAndSendsThemInOrder()
    {
        return RunWithWaitingAsync(false, async (window, agent, _) =>
        {
            Click(window, "Send now");
            await WaitForAsync(() => agent.Session.Calls.Count == 2);
            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));

            await WaitForAsync(() => agent.Session.Calls.Count == 3);
            Assert.Equal(["interrupt", "send second\n\nthird"], agent.Session.Calls[1..]);
        });
    }

    [Theory]
    [InlineData("make it higher", "make it higher")]
    [InlineData("like this\n\nFiles: jump.png", "like this")]
    public Task Sent_Edit_PutsTheTextIntoTheBoxAndKeepsTheDraft(string sent, string written)
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Send(window, sent);
            await WaitForAsync(() => agent.Session.Calls.Count == 1);
            var input = window.GetLogicalDescendants().OfType<TextBox>().Single();
            input.Text = "a draft";
            window.UpdateLayout();
            var message = window.GetLogicalDescendants().OfType<SentMessage>().Single();
            message.ContextFlyout!.ShowAt(message);
            var rows = ((Panel)((Flyout)message.ContextFlyout).Content!).Children.OfType<CommandRow>().ToArray();

            rows.Single(static row => row.Label == "Copy").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await WaitForAsync(() => !message.ContextFlyout.IsOpen);
            rows.Single(static row => row.Label == "Edit").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

            Assert.Equal(sent, await window.Clipboard!.TryGetTextAsync());
            Assert.Equal($"a draft\n{written}", input.Text);
            Assert.Single(agent.Session.Calls);
        });
    }

    [Fact]
    public Task Sent_Held_OpensTheMenuWithoutCoveringTheMessage()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var message = new SentMessage("make it higher", true, static () => true) { Margin = new Thickness(0, 100, 20, 0), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            var window = new Window { Width = 400, Height = 700, Content = message };
            window.Show();
            window.UpdateLayout();
            var bounds = new Rect(message.TranslatePoint(default, window)!.Value, message.Bounds.Size);

            using var finger = window.TouchBegin(bounds.Center);
            await WaitForAsync(() => message.ContextFlyout!.IsOpen);
            window.TouchEnd(finger, bounds.Center);

            Assert.True(message.ContextFlyout!.IsOpen);
            var menu = (Control)((Flyout)message.ContextFlyout).Content!;
            await WaitForAsync(() => menu.Bounds.Height > 0);
            Assert.True(window.PointToClient(menu.PointToScreen(default)).Y > bounds.Bottom);
            Assert.Empty(((ChatText)message.Child!).SelectedText);
            var rows = ((Panel)menu).Children.OfType<CommandRow>().ToArray();
            Assert.Equal(["Copy", "Select text", "Edit"], rows.Select(static row => row.Label));

            rows[1].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.Equal("make it higher", Assert.IsType<SelectionBox>(message.Child).SelectedText);
            Assert.Equal(bounds.Height, message.Bounds.Height, 1.0);
            window.FocusManager!.Focus(null);
            Assert.IsType<ChatText>(message.Child);

            rows[1].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var box = Assert.IsType<SelectionBox>(message.Child);
            box.SelectionStart = 5;
            box.SelectionEnd = 7;
            box.RaiseEvent(new ContextRequestedEventArgs());
            await WaitForAsync(() => box.ContextFlyout!.IsOpen);
            var copy = (CommandRow)((Flyout)box.ContextFlyout!).Content!;
            await WaitForAsync(() => copy.Bounds.Height > 0);
            Assert.True(window.PointToClient(copy.PointToScreen(new Point(0, copy.Bounds.Height))).Y < bounds.Top);
            copy.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("it", await window.Clipboard!.TryGetTextAsync());
            Assert.IsType<ChatText>(message.Child);
            window.Close();
        });
    }

    [Fact]
    public Task Waiting_SeveralMessages_StackUntilOpened()
    {
        return RunSlowAsync((window, workspace) =>
        {
            workspace.Show(true, null, [new WaitingMessage(1, "one", []), new WaitingMessage(2, "two", [])]);
            bool IsListShown() => window.GetLogicalDescendants().OfType<WaitingBubble>().Any(static bubble => bubble.IsShown());
            Assert.False(IsListShown());
            Assert.Contains("two", VisibleText(window));
            Assert.DoesNotContain("one", VisibleText(window));

            Click(window, "Show 2 waiting messages");
            Assert.True(IsListShown());
            Assert.Equal(["Edit", "Remove"], OpenWaiting(window, 0));
            Click(window, "Show less");
            Assert.False(IsListShown());

            Click(window, "2 waiting");
            workspace.Show(true, null, [new WaitingMessage(1, "one", [])]);
            Assert.True(IsListShown());
            Assert.Equal(["Send now", "Edit", "Remove"], OpenWaiting(window, 0));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Chat_ScrolledAway_OffersTheWayToTheEnd()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Send(window, "go");
            await WaitForAsync(() => agent.Session.Calls.Count == 1);
            agent.Session.Raise(AgentEvent.TextReceived(string.Join("\n\n", Enumerable.Repeat("one more line", 100))));
            var scroll = window.GetLogicalDescendants().OfType<ScrollViewer>().Single(static viewer => viewer.Name == "Scroller");
            var end = window.GetLogicalDescendants().OfType<Button>().Single(static button => button.Name == "EndButton");
            await WaitForAsync(() => scroll.Offset.Y > 500);
            window.UpdateLayout();
            Assert.False(end.IsVisible);

            scroll.Offset = new Vector(0, 100);
            window.UpdateLayout();
            Assert.True(end.IsVisible);
            Click(window, "Go to the end");

            await WaitForAsync(() => !end.IsVisible && scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height);
            Assert.Equal(scroll.Extent.Height - scroll.Viewport.Height, scroll.Offset.Y, 1.0);
        });
    }

    [Fact]
    public Task Waiting_LongMessage_ShowsALineUntilAskedForAll()
    {
        return RunSlowAsync((window, workspace) =>
        {
            workspace.Show(true, null, [new WaitingMessage(1, string.Join('\n', Enumerable.Repeat("a line of a long message", 4)), [])]);
            window.UpdateLayout();
            var bubble = window.GetLogicalDescendants().OfType<WaitingBubble>().Single();
            var height = bubble.Bounds.Height;
            Assert.Equal(["Show full message", "Send now", "Edit", "Remove"], OpenWaiting(window, 0));

            ClickWaiting(window, 0, "Show full message");
            workspace.Show(true, null, [bubble.Message, new WaitingMessage(2, "short", [])]);
            Click(window, "Show 2 waiting messages");
            window.UpdateLayout();

            Assert.True(bubble.Bounds.Height > height * 2);
            Assert.Equal(["Show less", "Edit", "Remove"], OpenWaiting(window, 0));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Waiting_ShortMessage_HasNothingMoreToShow()
    {
        return RunSlowAsync((window, workspace) =>
        {
            workspace.Show(false, null, [new WaitingMessage(1, "short", [])]);

            Assert.Equal(["Edit", "Remove"], OpenWaiting(window, 0));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Remove_WaitingMessage_TakesOnlyThatOneAway()
    {
        return RunWithWaitingAsync(false, async (window, _, _) =>
        {
            ClickWaiting(window, 0, "Remove");

            await WaitForAsync(() => GetWaiting(window) is ["third"]);
        });
    }

    [Fact]
    public Task Send_AgentTakesMessagesWhileItWorks_ShowsThemInTheChatOnceItReadThem()
    {
        return RunWithWaitingAsync(true, async (window, agent, _) =>
        {
            await WaitForAsync(() => agent.Session.Calls.Count == 3);
            Assert.Equal(["give second", "give third"], agent.Session.Calls[1..]);
            Assert.Equal(["second", "third"], GetWaiting(window));

            agent.Session.Raise(AgentEvent.TextReceived("Step one."));
            agent.Session.Read("second");
            agent.Session.Raise(AgentEvent.TextReceived("Step two."));
            await WaitForAsync(() => VisibleText(window).Contains("Step two."));

            Assert.Equal(["third"], GetWaiting(window));
            var shown = VisibleText(window);
            Assert.True(shown.IndexOf("Step one.") < shown.IndexOf("second"));
            Assert.True(shown.IndexOf("second") < shown.IndexOf("Step two."));
        });
    }

    [Fact]
    public Task Turn_EndsBeforeTheAgentReadAMessage_GoesOnUntilItAnswered()
    {
        return RunWithWaitingAsync(true, async (window, agent, _) =>
        {
            await WaitForAsync(() => agent.Session.Calls.Count == 3);
            bool IsWorking()
            {
                return window.GetLogicalDescendants().OfType<Button>().Any(static button => AutomationProperties.GetName(button) == "Stop" && button.IsShown());
            }

            agent.Session.Raise(AgentEvent.TextReceived("Done with one."));
            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
            await WaitForAsync(() => VisibleText(window).Contains("Done with one."));
            Assert.True(IsWorking());
            agent.Session.Read("second");
            agent.Session.Read("third");
            await WaitForAsync(() => GetWaiting(window).Length == 0);
            Assert.True(IsWorking());
            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));

            await WaitForAsync(() => !IsWorking());
            Assert.Equal(3, agent.Session.Calls.Count);
        });
    }

    [Fact]
    public Task Edit_MessageTheAgentHasButDidNotRead_IsTakenBackFirst()
    {
        return RunWithWaitingAsync(true, async (window, agent, input) =>
        {
            await WaitForAsync(() => agent.Session.Calls.Count == 3);

            ClickWaiting(window, 0, "Edit");
            await WaitForAsync(() => input.Text == "second");
            Assert.Equal("take back second", agent.Session.Calls[^1]);
            Click(window, "Cancel");
            await WaitForAsync(() => agent.Session.Calls.Count == 5);

            Assert.Equal("give second", agent.Session.Calls[^1]);
            Assert.Equal(["second", "third"], GetWaiting(window));
        });
    }

    [Fact]
    public Task Agent_StopsWithMessagesItDidNotRead_GetsThemAgain()
    {
        return RunWithWaitingAsync(true, async (window, agent, _) =>
        {
            await WaitForAsync(() => agent.Session.Calls.Count == 3);

            agent.Session.Raise(AgentEvent.Stopped("it broke"));

            await WaitForAsync(() => agent.Session.Calls.Count == 5);
            Assert.Equal(["dispose", "send second\n\nthird"], agent.Session.Calls[3..]);
        });
    }

    [Fact]
    public Task Send_CommandWhileTheAgentWorks_WaitsAndGoesOutAlone()
    {
        return RunWithWaitingAsync(true, async (window, agent, input) =>
        {
            await WaitForAsync(() => agent.Session.Calls.Count == 3);
            input.Text = "/compact";
            Click(window, "Send");
            input.Text = "fourth";
            Click(window, "Send");
            agent.Session.Read("second");
            agent.Session.Read("third");
            await WaitForAsync(() => GetWaiting(window) is ["/compact", "fourth"]);

            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));

            await WaitForAsync(() => agent.Session.Calls.Count == 4);
            Assert.Equal("send /compact", agent.Session.Calls[^1]);
            Assert.Equal(["fourth"], GetWaiting(window));
        });
    }

    [Fact]
    public Task Model_Chosen_ContinuesTheConversationWithIt()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            await WaitForAsync(() => VisibleText(window).Contains("Big 1"));
            var input = window.GetLogicalDescendants().OfType<TextBox>().Single();
            input.Text = "first";
            Click(window, "Send");
            await WaitForAsync(() => agent.Session.Calls.Count == 1);
            agent.Session.Raise(AgentEvent.SessionStarted("s1"));
            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<Button>().Any(b => AutomationProperties.GetName(b) == "Stop" && !b.IsShown()));

            var button = window.GetLogicalDescendants().OfType<AgentOptionsButton>().Single();
            button.Flyout!.ShowAt(button);
            ((Control)((Flyout)button.Flyout).Content!).GetLogicalDescendants().OfType<Button>()
                .Single(b => b.GetLogicalDescendants().OfType<TextBlock>().Any(static text => text.Text == "Small 1"))
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await WaitForAsync(() => VisibleText(window).Contains("Small 1"));
            input.Text = "second";
            Click(window, "Send");

            await WaitForAsync(() => agent.Session.Calls.Contains("send second"));
            Assert.Equal([null, "s1"], agent.Resumed);
            Assert.Equal(["", "model=small"], agent.Settings);
        });
    }

    [Fact]
    public Task Mode_Chosen_HasItsOwnButtonAndMenu()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            await WaitForAsync(() => VisibleText(window).Contains("Ask first"));
            var options = window.GetLogicalDescendants().OfType<AgentOptionsButton>().Single();
            options.Flyout!.ShowAt(options);
            Assert.DoesNotContain("Auto", GetMenuText(options));
            options.Flyout.Hide();

            var button = window.GetLogicalDescendants().OfType<ModeButton>().Single();
            button.Flyout!.ShowAt(button);
            Assert.Equal(["Ask first", "Asks before each change", "Auto", "Asks only when it is risky"], GetMenuText(button).Where(static text => text.Length > 0));
            ((Control)((Flyout)button.Flyout).Content!).GetLogicalDescendants().OfType<Button>().Last().RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await WaitForAsync(() => VisibleText(window).Contains("Auto") && !VisibleText(window).Contains("Ask first"));
            Assert.Equal("Mode: Auto", AutomationProperties.GetName(button));
            Send(window, "first");

            await WaitForAsync(() => agent.Session.Calls.Count == 1);
            Assert.Equal(["mode=auto"], agent.Settings);
        });
    }

    [Fact]
    public Task Slash_AtTheStart_OffersTheCommandsOfTheAgent()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<TextBox>().Any(static box => box.IsShown()));
            var input = window.GetLogicalDescendants().OfType<TextBox>().Single();
            input.Focus();
            window.KeyTextInput("/co");
            await WaitForAsync(() => VisibleText(window).Contains("/compact") && VisibleText(window).Contains("Show what is used"));

            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.Equal("/context ", input.Text);
            Assert.DoesNotContain("/compact", VisibleText(window));
            Assert.Empty(agent.Session.Calls);

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            await WaitForAsync(() => agent.Session.Calls.Contains("send /context"));
        });
    }

    [Fact]
    public Task Agent_ThatGoesOnWithAnotherSetting_KeepsItsSession()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            Send(window, "first");
            await WaitForAsync(() => agent.Session.Calls.Count == 1);
            agent.Session.Raise(AgentEvent.SettingChanged("model", "small"));
            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
            await WaitForAsync(() => VisibleText(window).Contains("Small 1") && window.GetLogicalDescendants().OfType<Button>().Any(b => AutomationProperties.GetName(b) == "Stop" && !b.IsShown()));

            Send(window, "second");

            await WaitForAsync(() => agent.Session.Calls.Contains("send second"));
            Assert.Single(agent.Resumed);
        });
    }

    [Fact]
    public Task Send_NotArrived_SaysItIsSendingAndGivesTheTextBack()
    {
        return RunSlowAsync(async (window, workspace) =>
        {
            var input = window.GetLogicalDescendants().OfType<TextBox>().First(static box => box.IsShown());
            input.Text = "first";
            Click(window, "Send");
            Assert.Contains("Sending…", VisibleText(window));
            input.Text = "second";

            workspace.Asked.SetResult(false);

            await WaitForAsync(() => input.Text == "first\nsecond");
            Assert.DoesNotContain("Sending…", VisibleText(window));
            Assert.All(window.GetLogicalDescendants().OfType<TextBlock>().Where(static text => text.IsShown()), static text => Assert.Equal(1, text.Opacity));
        });
    }

    [Fact]
    public Task Send_TakesLong_ShowsItAfterAWhile()
    {
        return RunSlowAsync(async (window, workspace) =>
        {
            window.GetLogicalDescendants().OfType<TextBox>().First(static box => box.IsShown()).Text = "first";
            Click(window, "Send");
            var text = window.GetLogicalDescendants().OfType<TextBlock>().Single(static text => text.Text == "Sending…");
            window.CaptureRenderedFrame();
            Assert.Equal(0, text.Opacity);

            await WaitForAsync(() =>
            {
                window.CaptureRenderedFrame();
                return text.Opacity == 1;
            });
        });
    }

    [Fact]
    public Task File_StillOnItsWay_IsWaitedForBeforeSending()
    {
        return RunSlowAsync(async (window, workspace) =>
        {
            var path = Path.GetTempFileName();
            await DropAsync(window, path);
            await WaitForAsync(() => VisibleText(window).Contains(Path.GetFileName(path)));
            Assert.False(FindButton(window, "Send").IsEnabled);

            workspace.Added.SetResult(path);

            await WaitForAsync(() => FindButton(window, "Send").IsEnabled);
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<Spinner>(), static spinner => spinner.IsShown());
            File.Delete(path);
        });
    }

    [Fact]
    public Task History_Opened_SaysThatItLoadsAndThatItIsEmpty()
    {
        return RunSlowAsync(async (window, workspace) =>
        {
            ClickMenuItem(window, "History");
            Assert.Contains("Loading…", VisibleText(window));

            workspace.Saved.SetResult([]);

            await WaitForAsync(() => VisibleText(window).Contains("No earlier chats."));

            var chat = window.GetLogicalDescendants().OfType<ChatPane>().Single();
            Assert.True(chat.CloseHistory());
            Assert.DoesNotContain("No earlier chats.", VisibleText(window));
            Assert.False(chat.CloseHistory());
        });
    }

    [Fact]
    public Task Stop_Pressed_SaysSoUntilTheAgentStopsOrGoesOn()
    {
        return RunSlowAsync((window, workspace) =>
        {
            workspace.Show(true, null, [new WaitingMessage(1, "next", [])]);
            Click(window, "Stop");
            Assert.Contains("Stopping…", VisibleText(window));
            Assert.True(FindButton(window, "Stop").IsEffectivelyEnabled);

            workspace.Show(true, null, []);
            Assert.Contains("Thinking…", VisibleText(window));

            Click(window, "Stop");
            workspace.Show(false, null, []);
            workspace.Show(true, null, []);
            Assert.Contains("Thinking…", VisibleText(window));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Permission_Answered_TakesNoSecondAnswer()
    {
        return RunSlowAsync((window, workspace) =>
        {
            workspace.Show(true, new WorkspacePermission("1", "Run?", "ls", false), []);
            Click(window, "Allow");
            Assert.False(FindButton(window, "Allow").IsEffectivelyEnabled);

            workspace.Show(true, new WorkspacePermission("2", "Run?", "ls", false), []);
            Assert.True(FindButton(window, "Allow").IsEffectivelyEnabled);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task History_ChatChosen_ShowsThatItOpens()
    {
        return RunSlowAsync(async (window, workspace) =>
        {
            workspace.Saved.SetResult([new SavedChat("1", "Older", DateTime.UnixEpoch)]);
            ClickMenuItem(window, "History");
            await WaitForAsync(() => VisibleText(window).Contains("Older"));

            ClickIcon(window, "Older");

            Assert.Contains(window.GetLogicalDescendants().OfType<Spinner>(), static spinner => spinner.IsShown());
            Assert.False(window.GetLogicalDescendants().OfType<Button>().Single(static button => button.IsShown() && button.GetLogicalDescendants().OfType<TextBlock>().Any(static text => text.Text == "Older")).IsEffectivelyEnabled);
        });
    }

    [Fact]
    public Task Branch_ProjectIsAWorktree_ShowsItWithItsBranch()
    {
        return RunSlowAsync((window, workspace) =>
        {
            Assert.DoesNotContain(VisibleText(window), static text => text.StartsWith("canopy/", StringComparison.Ordinal));

            workspace.ShowBranch("canopy/Game-2");

            Assert.Contains("canopy/Game-2", VisibleText(window));
            Assert.Contains("New chat", VisibleText(window));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Repository_ProjectHasOne_IsShownInsteadOfTheProject()
    {
        return RunSlowAsync((window, workspace) =>
        {
            var label = window.GetLogicalDescendants().OfType<ProjectLabel>().Single();
            label.Show(string.Empty, string.Empty, isKnown: false);
            Assert.False(label.IsShown());

            workspace.ShowBranch("main", "Fireflies");

            Assert.True(label.IsShown());
            Assert.Contains("Fireflies", VisibleText(window));

            workspace.ShowBranch(string.Empty);

            var requests = 0;
            label.SetupRequested += () => requests++;
            Click(window, "Set up git");
            Assert.Equal(1, requests);

            label.SetSettingUp(true);
            Assert.False(FindButton(window, "Setting up git…").IsEffectivelyEnabled);
            label.SetSettingUp(false);

            workspace.ShowBranch("main", "Fireflies");
            Assert.Contains("Fireflies", VisibleText(window));
            Assert.DoesNotContain("Set up git", VisibleText(window));
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(400, false, new[] { "Fireflies", "feature/softer-landing" })]
    [InlineData(190, false, new[] { "Fireflies" })]
    [InlineData(400, true, new[] { "Fireflies" })]
    public Task Branch_WithoutRoomForItsFullName_IsOnlyItsIcon(double width, bool isTouch, string[] expected)
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var label = new ProjectLabel(new WorkspaceInfo(1, "Game", "/game", string.Empty, string.Empty), isTouch);
            label.Show("Fireflies", "feature/softer-landing");
            var window = new Window { Width = width, Height = 100, Content = label };
            window.Show();
            window.UpdateLayout();

            var shown = label.GetLogicalDescendants().OfType<FirstFitPanel>().Single().Shown!;
            Assert.Equal(expected, shown.GetLogicalDescendants().OfType<TextBlock>().Where(static text => text.IsShown()).Select(static text => text.Text));
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(700)]
    [InlineData(400)]
    [InlineData(300)]
    public Task Repository_ChatOfAnyWidth_KeepsItsWholeName(double width)
    {
        return RunSlowAsync((window, workspace) =>
        {
            window.Width = width;
            workspace.ShowBranch("feature/a-very-long-name-of-a-branch-for-softer-landing", "Fireflies", [new AgentOption("model", "Model", "big", [new AgentChoice("big", "A model with a long name", string.Empty)]), new AgentOption(AgentOption.ModeId, "Mode", "edits", [new AgentChoice("edits", "Accept edits", string.Empty)])]);
            window.UpdateLayout();

            var choices = window.GetLogicalDescendants().OfType<ProjectLabel>().Single().GetLogicalDescendants().OfType<FirstFitPanel>().Single();
            Assert.All(choices.Children, static choice => Assert.True(choice.ClipToBounds));
            var name = choices.Shown!.GetLogicalDescendants().OfType<TextBlock>().Single(static text => text.Text == "Fireflies");
            Assert.True(name.Bounds.Width > 0);
            Assert.False(name.TextLayout.TextLines[0].HasCollapsed);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Repository_TappedOnAPhone_TellsTheBranch()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var label = new ProjectLabel(new WorkspaceInfo(1, "Game", "/game", "Engine", string.Empty), isTouch: true);
            label.Show("Fireflies", "feature/dust");
            var window = new Window { Width = 400, Height = 300, Content = label };
            window.Show();
            var button = label.GetLogicalDescendants().OfType<Button>().Single();
            Assert.Contains("feature/dust", AutomationProperties.GetName(button));

            button.Flyout!.ShowAt(button);

            Assert.Equal(["Fireflies", "Engine", "feature/dust"], ((Control)((Flyout)button.Flyout).Content!).GetLogicalDescendants().OfType<TextBlock>().Select(static text => text.Text));
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Usage_AgentTellsIt_ShowsWhatIsUsedOfTheWindowsForEverything()
    {
        return RunAsync(AgentStatus.Ready, async (window, agent) =>
        {
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<TextBox>().Single().IsShown());
            var button = window.GetLogicalDescendants().OfType<UsageButton>().Single();
            Assert.False(button.IsShown());

            var now = TimeProvider.System.GetUtcNow();
            agent.Usage.Set([new AgentMeter("5 hours", string.Empty, 38, now.AddHours(3)), new AgentMeter("Week", string.Empty, 85, now.AddDays(3)), new AgentMeter("Week", "Opus", 100, null)]);
            await WaitForAsync(button.IsShown);
            Assert.Equal("Usage: 85% used", AutomationProperties.GetName(button));

            button.Flyout!.ShowAt(button);
            var text = GetMenuText(button);
            Assert.Equal(["Test usage", "5 hours", "38% used"], text[..3]);
            Assert.StartsWith("Resets at ", text[3]);
            Assert.Equal(["Week", "85% used"], text[4..6]);
            Assert.StartsWith("Resets on ", text[6]);
            Assert.Equal(["Week, Opus", "100% used"], text[7..]);

            agent.Usage.Set([]);
            await WaitForAsync(() => !button.IsShown());
        });
    }
}
