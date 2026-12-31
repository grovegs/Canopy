using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using GroveGames.Canopy.App;
using GroveGames.Canopy.App.Chats;
using GroveGames.Canopy.App.Games;
using GroveGames.Canopy.App.Workspaces;
using GroveGames.Canopy.Desktop.Computers;
using GroveGames.Canopy.Desktop.Games;
using GroveGames.Canopy.Desktop.Updates;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Desktop.Tests.Computers;

public sealed class RemoteTabsTests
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

        public Task SendAsync(string text, ImmutableArray<string> files, CancellationToken cancellationToken)
        {
            _calls.Add(string.Join(" + ", ["send " + text, .. files]));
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
            _events.Writer.TryComplete();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestAgent : IAgent
    {
        private readonly AgentUsage _usage;
        private TestSession _session;

        public string Id => "test";
        public string Name => "Test";
        public string Icon => "M1,8 H15";
        public string InstallCommand => string.Empty;
        public ImmutableArray<AgentSignInMethod> SignInMethods => [];
        public bool LocksChats => true;
        public AgentUsage Usage => _usage;
        public TestSession Session => _session;

        public TestAgent()
        {
            _usage = new AgentUsage();
            _session = new TestSession();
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
            return Task.FromResult(new AgentFeatures([new AgentOption("model", "Model", value.Length > 0 ? value : "big", [new AgentChoice("big", "Big 1", "Thinks long"), new AgentChoice("small", "Small 1", string.Empty)])], [new AgentCommand("compact", "Make room"), new AgentCommand("context", "Show what is used")]));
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
            _session = new TestSession();
            return Task.FromResult<IAgentSession>(_session);
        }
    }

    private sealed class TestGame : IGameStream
    {
        private readonly List<string> _calls;
        private byte[]? _frame;
        private bool _isPaused;

        public bool IsRunning => true;
        public bool HasFrame => _frame is not null;
        public bool IsPaused => _isPaused;
        public List<string> Calls => _calls;

        public event Action? RunningChanged;
        public event Action? FrameReady;

        public TestGame()
        {
            _calls = [];
        }

        public void Show(byte[] frame)
        {
            _frame = frame;
            FrameReady?.Invoke();
        }

        public bool TryTakeFrame(ref byte[] buffer, out int length)
        {
            buffer = [.. _frame!];
            length = buffer.Length;
            return true;
        }

        public void SetView(int width, int height, double scale)
        {
            Add($"view {width}x{height}");
        }

        public void SetPaused(bool isPaused)
        {
            _isPaused = isPaused;
            RunningChanged?.Invoke();
        }

        public void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y)
        {
            Add(string.Create(CultureInfo.InvariantCulture, $"{phase} {x:0.00} {y:0.00}"));
        }

        public void SendScroll(double x, double y)
        {
        }

        public void SendKey(ushort usage, string text, bool isPressed)
        {
            Add($"key {text} {isPressed}");
        }

        public void ResetInput()
        {
        }

        public bool Has(string call)
        {
            lock (_calls)
            {
                return _calls.Contains(call);
            }
        }

        private void Add(string call)
        {
            lock (_calls)
            {
                _calls.Add(call);
            }
        }
    }

    private sealed class TestEngine : IEngine
    {
        private readonly TestGame _game;
        private readonly List<string> _calls;
        private GameSize _size;

        public string Name => "Engine";
        public ImmutableArray<EngineCommand> Commands => [new EngineCommand("play", "Run the game")];
        public string Icon => "M0,0 L16,16";
        public TestGame Game => _game;
        public GameSize Size => _size;
        public List<string> Calls => _calls;

        public TestEngine()
        {
            _game = new TestGame();
            _calls = [];
        }

        public bool Supports(string directory)
        {
            return true;
        }

        public string GetIgnoreTemplate(string directory)
        {
            return "Unity";
        }

        public string GetInstructions(string directory)
        {
            return string.Empty;
        }

        public string? FindGameIcon(string directory)
        {
            var path = Path.Combine(directory, "icon.png");
            return File.Exists(path) ? path : null;
        }

        public IGameStream? GetStream(string directory)
        {
            return _game;
        }

        public Task ResizeAsync(string directory, GameSize size, CancellationToken cancellationToken)
        {
            _size = size;
            return Task.CompletedTask;
        }

        public Task<EngineResult> OpenAsync(string directory, string answer, CancellationToken cancellationToken)
        {
            _calls.Add("open " + Path.GetFileName(directory));
            return Task.FromResult(EngineResult.Open());
        }

        public Task<string> RunAsync(string directory, string command, CancellationToken cancellationToken)
        {
            return Task.FromResult($"Engine ran {command}.");
        }

        public async Task<EngineResult> WaitAsync(string directory, EngineStatus known, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);
            return EngineResult.Closed();
        }

        public Task AnswerAsync(string directory, string answer, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task<EngineResult> CloseAsync(string directory, string answer, CancellationToken cancellationToken)
        {
            _calls.Add($"close {Path.GetFileName(directory)} {answer}".TrimEnd());
            return Task.FromResult(answer.Length > 0 ? EngineResult.Closed() : EngineResult.Question("Save first?", "A.unity", [new EngineChoice(EngineChoiceKind.Answer, "Discard", "discard")]));
        }
    }

    private static Task RunAsync(Func<Window, Window, TestAgent, TestEngine, Task> test)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
            Directory.CreateDirectory(Path.Combine(root, "One"));
            await File.WriteAllBytesAsync(Path.Combine(root, "One", "icon.png"), Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
            var agent = new TestAgent();
            var engine = new TestEngine();
            var mac = Open(agent, engine, Path.Combine(root, "mac"), Path.Combine(root, "One"), FindFreePort());
            var notebook = Open(new TestAgent(), new TestEngine(), Path.Combine(root, "notebook"), null);
            await PairAsync(mac, notebook);
            await test(mac, notebook, agent, engine);
            await CloseAsync(notebook);
            await CloseAsync(mac);
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(root, recursive: true);
        });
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

    private static MainWindow Open(TestAgent agent, TestEngine engine, string data, string? directory, int port = 0)
    {
        var window = new MainWindow([agent], [engine], _ => throw new InvalidOperationException("This engine has a stream and needs no link."), data, new IPEndPoint(IPAddress.Loopback, port), new Updater(data, default, new HttpClient(), null, TimeProvider.System), VideoLibrary.CreateIfNeeded(Path.Combine(Path.GetTempPath(), "canopy-test-openh264"), TimeProvider.System), TimeProvider.System, directory);
        window.Show();
        return window;
    }

    private static async Task PairAsync(Window mac, Window notebook)
    {
        ChooseInMenu(mac, $"Use {ThisComputer.LabelInText} from another device…");
        mac.GetLogicalDescendants().OfType<ToggleSwitch>().Single(static button => button.Name == "AccessSwitch").IsChecked = true;
        await WaitForAsync(() => IsShown(mac, "It works once"));
        Click(mac, "Copy link for a computer");
        await WaitForAsync(() => IsShown(mac, "Copied."));
        var link = await mac.Clipboard!.TryGetTextAsync();
        ChooseInMenu(notebook, "Connect to another computer…");
        notebook.GetLogicalDescendants().OfType<TextBox>().Single(static box => box.Name == "LinkBox" && box.IsShown()).Text = link;
        Click(notebook, "Connect");
        await WaitForAsync(() => IsShown(mac, "Allow “"));
        Click(mac, "Allow");
        Click(mac, "Close settings");
        await WaitForAsync(() => FindTab(notebook) is not null);
    }

    private static async Task CloseAsync(Window window)
    {
        var isClosed = false;
        window.Closed += (_, _) => isClosed = true;
        window.Close();

        while (!isClosed)
        {
            foreach (var label in (ReadOnlySpan<string>)["Quit", "Discard"])
            {
                if (FindButton(window, label) is not null)
                {
                    Click(window, label);
                }
            }

            await Task.Delay(5);
        }
    }

    private static void ChooseInMenu(Window window, string label)
    {
        Click(window, "Computers");
        ClickItem(window.GetLogicalDescendants().OfType<ComputersMenu>().Single(), label);
        window.UpdateLayout();
    }

    private static void ClickItem(ILogical parent, string label)
    {
        parent.GetLogicalDescendants().OfType<Button>()
            .First(b => b.IsShown() && b.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == label))
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    private static Button? FindButton(ILogical parent, string label)
    {
        return parent.GetLogicalDescendants().OfType<Button>().SingleOrDefault(b => b.IsShown() && (Equals(b.Content, label) || AutomationProperties.GetName(b) == label));
    }

    private static void Click(ILogical parent, string label)
    {
        FindButton(parent, label)!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    private static WorkspaceTab? FindTab(Window window)
    {
        return window.GetLogicalDescendants().OfType<WorkspaceTab>().SingleOrDefault(tab => tab.IsShown());
    }

    private static async Task SelectTabAsync(Window window)
    {
        window.UpdateLayout();
        var tab = FindTab(window)!;
        var point = tab.TranslatePoint(new Point(5, 5), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        await WaitForAsync(() => window.GetLogicalDescendants().OfType<ChatPane>().Any(pane => pane.IsShown()));
    }

    private static void Drag(Window window, GridSplitter border, double distance)
    {
        window.UpdateLayout();
        var point = border.TranslatePoint(new Point(2, 200), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseMove(point + new Point(distance / 2, 0));
        window.UpdateLayout();
        window.MouseMove(point + new Point(distance, 0));
        window.UpdateLayout();
        window.MouseUp(point + new Point(distance, 0), MouseButton.Left);
        window.UpdateLayout();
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

    private static bool HasSize(Window window, string size)
    {
        var hasSize = OpenSizes(window).GetLogicalDescendants().OfType<Button>().Any(button => button.GetLogicalDescendants().OfType<TextBlock>().Any(text => text.Text == size) && button.GetLogicalDescendants().OfType<Decorator>().Any(static mark => mark.Child is Avalonia.Controls.Shapes.Path));
        window.GetLogicalDescendants().OfType<ChatMenu>().Single(menu => menu.IsShown()).Close();
        return hasSize;
    }

    private static GameSizeMenu OpenSizes(Window window)
    {
        ClickMenuItem(window, "Game size");
        var menu = window.GetLogicalDescendants().OfType<ChatMenu>().Single(menu => menu.IsShown());
        return ((Control)((Flyout)menu.Flyout!).Content!).GetLogicalDescendants().OfType<GameSizeMenu>().Single();
    }

    private static TextBlock? FindSize(GameSizeMenu menu, string label)
    {
        return menu.GetLogicalDescendants().OfType<TextBlock>().SingleOrDefault(text => text.Text == label);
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

    private static void Send(Window window, string text)
    {
        window.GetLogicalDescendants().OfType<TextBox>().Single(box => box.IsShown()).Text = text;
        Click(window, "Send");
    }

    private static bool IsShown(ILogical window, string text)
    {
        return window.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.IsShown() && (t.Inlines is { Count: > 0 } ? t.Inlines.Text : t.Text)?.Contains(text) == true);
    }

    private static async Task WaitForAsync(Func<bool> condition, Func<string>? describe = null)
    {
        var watch = Stopwatch.StartNew();

        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), describe?.Invoke() ?? "Timed out.");
            await Task.Delay(5);
        }
    }

    [Fact]
    public Task Chat_FromBothSides_IsOneConversation()
    {
        return RunAsync(async (mac, notebook, agent, _) =>
        {
            await SelectTabAsync(notebook);
            await WaitForAsync(() => FindButton(notebook, "Send") is not null);

            Send(notebook, "jump higher");
            await WaitForAsync(() => IsShown(mac, "jump higher") && IsShown(notebook, "jump higher") && FindButton(notebook, "Stop") is not null);
            Assert.Equal(["send jump higher"], agent.Session.Calls);

            agent.Session.Raise(AgentEvent.TextReceived("It **jumps"));
            await WaitForAsync(() => IsShown(notebook, "jumps"));
            agent.Session.Raise(AgentEvent.TextReceived(" higher**. ğ"));
            await WaitForAsync(() => IsShown(notebook, "It jumps higher. ğ") && IsShown(mac, "It jumps higher. ğ"));
            agent.Session.Raise(AgentEvent.MessageCompleted());
            agent.Session.Raise(AgentEvent.PermissionRequested("p1", "Run this command?", "rm x", true));
            await WaitForAsync(() => IsShown(notebook, "rm x") && IsShown(mac, "rm x"));

            Click(notebook, "Computers");
            Assert.True(IsShown(notebook, "1 tab, 1 needs an answer"));
            Click(notebook, "Computers");
            Click(notebook, "Don't allow");
            await WaitForAsync(() => !IsShown(mac, "rm x") && !IsShown(notebook, "rm x"));
            Assert.Equal("p1 Deny", agent.Session.Calls[^1]);

            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
            await WaitForAsync(() => FindMenuItem(notebook, "New chat").IsEnabled);
            Send(mac, "and lower");
            await WaitForAsync(() => IsShown(notebook, "and lower"));
            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
            await WaitForAsync(() => FindMenuItem(notebook, "New chat").IsEnabled);

            ClickMenuItem(notebook, "New chat");
            await WaitForAsync(() => !IsShown(mac, "jump higher") && !IsShown(notebook, "and lower") && FindMenuItem(notebook, "History").IsEnabled);
            ClickMenuItem(notebook, "History");
            await WaitForAsync(() => IsShown(notebook, "jump higher"));
            ClickItem(notebook.GetLogicalDescendants().OfType<ChatPane>().Single(pane => pane.IsShown()), "jump higher");
            await WaitForAsync(() => IsShown(mac, "It jumps higher. ğ") && IsShown(notebook, "and lower"));
        });
    }

    [Fact]
    public Task EngineCommand_FromTheOtherComputer_RunsWithoutTheAgent()
    {
        return RunAsync(async (mac, notebook, agent, _) =>
        {
            await SelectTabAsync(notebook);
            await WaitForAsync(() => FindButton(notebook, "Send") is not null);
            Send(notebook, "jump higher");
            await WaitForAsync(() => FindButton(notebook, "Stop") is not null);

            await WaitForAsync(() =>
            {
                Send(notebook, "/play");
                return string.IsNullOrEmpty(notebook.GetLogicalDescendants().OfType<TextBox>().Single(box => box.IsShown()).Text);
            });
            await WaitForAsync(() => IsShown(notebook, "Engine ran play.") && IsShown(mac, "Engine ran play."));

            Assert.Equal(["send jump higher"], agent.Session.Calls);
            Assert.False(IsShown(mac, "Working on it…"));
        });
    }

    [Fact]
    public Task Game_OnTheOtherComputer_IsShownAndPlayed()
    {
        return RunAsync(async (mac, notebook, _, engine) =>
        {
            var frame = new byte[Nv12Picture.GetLength(100, 100)];
            Nv12Picture.WriteHeader(frame, 100, 100, 100);
            await SelectTabAsync(notebook);
            var view = notebook.GetLogicalDescendants().OfType<StreamGameView>().Single(view => view.IsShown());
            await WaitForAsync(() => view.IsRunning && FindTab(notebook)!.GetLogicalDescendants().OfType<Image>().Any(), () => $"running {view.IsRunning}");

            for (var i = 1; i <= 10; i++)
            {
                engine.Game.Show(frame);
                await WaitForAsync(() => view.ShownFrames >= i, () => $"frame {i}, shown {view.ShownFrames}, paused {engine.Game.IsPaused}");
            }

            var here = mac.GetLogicalDescendants().OfType<StreamGameView>().Single(view => view.IsShown());
            await WaitForAsync(() => here.IsRunning && here.ShownFrames > 0);

            notebook.UpdateLayout();
            var center = view.TranslatePoint(new Point(view.Bounds.Width / 2, view.Bounds.Height / 2), notebook)!.Value;
            notebook.MouseDown(center, MouseButton.Left);
            notebook.MouseUp(center, MouseButton.Left);
            notebook.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
            await WaitForAsync(() => engine.Game.Has("Pressed 0.50 0.50") && engine.Game.Has("key a True"));
            Assert.True(engine.Game.Has($"view {(int)view.Bounds.Width}x{(int)view.Bounds.Height}"));
        });
    }

    [Fact]
    public Task Size_AddedOnTheOtherComputer_IsAChoiceOnBothAndGoesToTheEngine()
    {
        return RunAsync(async (mac, notebook, _, engine) =>
        {
            await SelectTabAsync(notebook);
            await WaitForAsync(() => FindTab(notebook)!.View.Workspace.State.IsStarted);

            var menu = OpenSizes(notebook);
            var text = menu.GetLogicalDescendants().OfType<TextBox>().Single();
            text.Text = "small";
            Click(menu, "Add");
            Assert.True(engine.Size.IsEmpty);
            text.Text = "390 x 844";
            Click(menu, "Add");
            await WaitForAsync(() => engine.Size == new GameSize(390, 844) && HasSize(notebook, "390 × 844") && HasSize(mac, "390 × 844"));

            menu = OpenSizes(mac);
            ClickItem(menu, "1080 × 1920");
            await WaitForAsync(() => engine.Size == new GameSize(1080, 1920) && HasSize(notebook, "1080 × 1920"));

            menu = OpenSizes(notebook);
            menu.GetLogicalDescendants().OfType<Button>().First(button => Equals(ToolTip.GetTip(button), "Remove 1080 × 1920")).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await WaitForAsync(() => engine.Size.IsEmpty && HasSize(notebook, "Automatic"));
            Assert.Null(FindSize(OpenSizes(mac), "1080 × 1920"));
        });
    }

    [Fact]
    public Task Border_OnlyMovesWhenTheUserDragsIt()
    {
        return RunAsync(async (mac, _, _, _) =>
        {
            mac.UpdateLayout();
            var game = mac.GetLogicalDescendants().OfType<StreamGameView>().Single(view => view.IsShown());
            var border = mac.GetLogicalDescendants().OfType<GridSplitter>().Single(splitter => splitter.IsShown());
            var width = game.Bounds.Width;

            Drag(mac, border, -200);
            Assert.Equal(width - 200, game.Bounds.Width, 2.0);
            width = game.Bounds.Width;

            foreach (var size in (string[])["1080 × 1920", "1920 × 1080", "Automatic"])
            {
                ClickItem(OpenSizes(mac), size);
                await WaitForAsync(() => HasSize(mac, size));
                mac.UpdateLayout();
                Assert.Equal(width, game.Bounds.Width);
            }

            Drag(mac, border, 5000);
            Assert.Equal(320, mac.GetLogicalDescendants().OfType<ChatPane>().Single(pane => pane.IsShown()).Bounds.Width, 1.0);
        });
    }

    [Fact]
    public Task Settings_OpenedWhileOnAnotherComputer_StayOnIt()
    {
        return RunAsync(async (_, notebook, _, _) =>
        {
            await SelectTabAsync(notebook);

            Click(notebook, "Settings");
            Click(notebook, "Other devices");
            Click(notebook, "Close settings");

            Assert.Equal("One", FindTab(notebook)?.View.Workspace.Info.Name);
        });
    }

    [Fact]
    public Task Tabs_ClosedAndOpenedFromTheOtherComputer_FollowOnBothSides()
    {
        return RunAsync(async (mac, notebook, _, engine) =>
        {
            await SelectTabAsync(notebook);
            await WaitForAsync(() => FindTab(notebook)!.View.Workspace.State.IsStarted);
            Click(FindTab(notebook)!, "Close tab");
            await WaitForAsync(() => IsShown(notebook, "Save first?") && IsShown(mac, "Save first?"));

            Click(notebook, "Discard");
            await WaitForAsync(() => FindTab(mac) is null && FindTab(notebook) is null);
            Assert.Equal(["open One", "close One", "close One discard"], engine.Calls);

            ClickItem(notebook, "One");
            await WaitForAsync(() => FindTab(mac) is not null && FindTab(notebook) is { } tab && tab.View.Workspace.State.IsStarted && tab.View.IsShown());
            Assert.Equal("open One", engine.Calls[^1]);
        });
    }

    [Fact]
    public Task Connection_LostAndBack_ShowsWhatHappenedMeanwhile()
    {
        return RunAsync(async (mac, notebook, agent, _) =>
        {
            await SelectTabAsync(notebook);
            await WaitForAsync(() => FindButton(notebook, "Send") is not null);
            Send(notebook, "first");
            await WaitForAsync(() => IsShown(notebook, "first"));
            ChooseInMenu(mac, $"Use {ThisComputer.LabelInText} from another device…");
            var access = mac.GetLogicalDescendants().OfType<ToggleSwitch>().Single(static button => button.Name == "AccessSwitch");

            access.IsChecked = false;
            await WaitForAsync(() => IsShown(notebook, "Reconnecting…"));
            Assert.True(IsShown(notebook, "first"));
            Assert.Equal(1, notebook.GetLogicalDescendants().OfType<TextBlock>().Single(static text => text.IsShown() && text.Text == "Reconnecting…").Opacity);
            Assert.False(FindButton(notebook, "Stop")!.IsEnabled);
            agent.Session.Raise(AgentEvent.TextReceived("done"));
            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
            Click(mac, "Close settings");
            await WaitForAsync(() => IsShown(mac, "done"));

            access.IsChecked = true;
            await WaitForAsync(() => IsShown(notebook, "done"));
            Assert.True(FindButton(notebook, "Send")!.IsEnabled);
            Assert.False(IsShown(notebook, "Reconnecting…"));
        });
    }

    [Fact]
    public Task Files_FromAnotherComputer_ArriveWhereTheAgentCanReadThem()
    {
        return RunAsync(async (mac, notebook, agent, _) =>
        {
            await SelectTabAsync(notebook);
            await WaitForAsync(() => FindButton(notebook, "Send") is not null);
            var folder = Directory.CreateTempSubdirectory("canopy-test-").FullName;
            var path = Path.Combine(folder, "my hero.png");
            var content = new byte[5 * 1024 * 1024 + 1];
            new Random(1).NextBytes(content);
            await File.WriteAllBytesAsync(path, content);

            await DropAsync(notebook, path);
            await WaitForAsync(() => notebook.GetLogicalDescendants().OfType<AttachedFile>().SingleOrDefault()?.Path is not null);
            Send(notebook, "use this");
            await WaitForAsync(() => agent.Session.Calls.Count == 1);

            var received = agent.Session.Calls[0]["send use this + ".Length..];
            Assert.NotEqual(path, received);
            Assert.Equal("my hero.png", Path.GetFileName(received));
            Assert.Equal(content, await File.ReadAllBytesAsync(received));
            await WaitForAsync(() => IsShown(mac, "Files: my hero.png"));
            agent.Session.Raise(AgentEvent.TurnCompleted(false, string.Empty));
            await WaitForAsync(() => !FindTab(notebook)!.View.Workspace.State.IsWorking);

            await using (var big = File.Create(Path.Combine(folder, "too big.bin")))
            {
                big.SetLength(100 * 1024 * 1024 + 1);
            }

            var remote = FindTab(notebook)!.View.Workspace;
            Assert.Equal(["play", "compact"], (await remote.GetCommandsAsync()).Select(static command => command.Name).Take(2));
            await File.WriteAllTextAsync(Path.Combine(remote.Info.Directory, "Goblin.cs"), string.Empty, TestContext.Current.CancellationToken);
            Assert.Equal(["Goblin.cs"], await remote.FindFilesAsync("goblin"));

            Assert.False(await FindTab(notebook)!.View.Workspace.AskAsync("read this", [path]));
            Assert.False(await FindTab(notebook)!.View.Workspace.AskAsync("read this", [Path.Combine(Path.GetDirectoryName(received)!, "..", "..", "chat.jsonl")]));

            await DropAsync(notebook, Path.Combine(folder, "too big.bin"));
            await WaitForAsync(() => IsShown(notebook, "could not be sent"));
            Assert.Empty(notebook.GetLogicalDescendants().OfType<AttachedFile>());
            Directory.Delete(folder, recursive: true);
        });
    }

    [Fact]
    public Task Menu_RenameAndClose_ReachTheTab()
    {
        return RunAsync(async (mac, _, _, _) =>
        {
            await WaitForAsync(() => FindTab(mac) is not null);
            ClickMenuItem(mac, "Rename");
            var editor = FindTab(mac)!.GetLogicalDescendants().OfType<TextBox>().Single();
            Assert.True(editor.IsVisible);
            editor.Text = "Goblins";
            editor.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            await WaitForAsync(() => FindTab(mac)!.View.Workspace.State.Title == "Goblins");

            ClickMenuItem(mac, "Close tab");
            await WaitForAsync(() => IsShown(mac, "Save first?"));
            Click(mac, "Discard");
            await WaitForAsync(() => FindTab(mac) is null);
        });
    }

    [Fact]
    public Task Tab_OfAProjectWithGit_ClosesOpensAgainAndIsDeletedFromTheOtherComputer()
    {
        return RunAsync(async (mac, notebook, _, _) =>
        {
            await SelectTabAsync(notebook);
            var game = FindTab(mac)!.View.Workspace.Info.Directory;
            await GitAsync(game, "init", "-q");
            await GitAsync(game, "add", ".");
            await GitAsync(game, "commit", "-q", "--allow-empty", "-m", "first");
            ClickMenuItem(mac, "Close tab");
            await WaitForAsync(() => IsShown(mac, "Save first?"));
            Click(mac, "Discard");
            await WaitForAsync(() => FindTab(notebook) is null);

            ClickItem(notebook, "One");
            await WaitForAsync(() => FindTab(notebook) is { } tab && tab.View.IsShown() && tab.View.Workspace.State.IsStarted);
            var remote = FindTab(notebook)!.View.Workspace;
            Assert.NotEmpty(remote.Info.TabId);
            remote.Rename("Goblins");
            await File.WriteAllTextAsync(Path.Combine(remote.Info.Directory, "goblin.txt"), "x", TestContext.Current.CancellationToken);
            await WaitForAsync(() => remote.State.Title == "Goblins");
            ClickMenuItem(notebook, "Close tab");
            await WaitForAsync(() => IsShown(notebook, "Save first?"));
            Click(notebook, "Discard");
            await WaitForAsync(() => FindTab(mac) is null && FindTab(notebook) is null && !Directory.Exists(remote.Info.Directory));

            ClickItem(notebook, "Goblins");
            await WaitForAsync(() => FindTab(notebook) is { } tab && tab.View.IsShown() && tab.View.Workspace.State.IsStarted);
            Assert.True(File.Exists(Path.Combine(FindTab(notebook)!.View.Workspace.Info.Directory, "goblin.txt")));

            ClickMenuItem(notebook, "Delete");
            await WaitForAsync(() => IsShown(notebook, "1 changed file and this chat will be deleted."));
            Click(notebook, "Delete");
            await WaitForAsync(() => IsShown(notebook, "Save first?"));
            Click(notebook, "Discard");
            await WaitForAsync(() => FindTab(mac) is null && FindTab(notebook) is null && !IsShown(notebook, "Goblins"));

            notebook.GetVisualDescendants().OfType<Button>().Single(static button => button.IsShown() && AutomationProperties.GetName(button) == "Remove One from list").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitForAsync(() => IsShown(notebook, "are not deleted"));
            Click(notebook, "Remove");
            await WaitForAsync(() => !notebook.GetVisualDescendants().OfType<Button>().Any(static button => AutomationProperties.GetName(button) == "Remove One from list"));
            Assert.True(Directory.Exists(game));
        });
    }

    private static async Task GitAsync(string directory, params string[] arguments)
    {
        var result = await CommandRunner.RunAsync(new ProcessStartInfo("git", ["-C", directory, "-c", "user.name=t", "-c", "user.email=t@example.com", .. arguments]), TestContext.Current.CancellationToken);
        Assert.Equal(0, result.ExitCode);
    }
}
