using System.Collections.Immutable;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Channels;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.LogicalTree;
using GroveGames.Canopy.App;
using GroveGames.Canopy.App.Motions;
using GroveGames.Canopy.App.Workspaces;
using GroveGames.Canopy.Desktop.Computers;
using GroveGames.Canopy.Desktop.Settings;
using GroveGames.Canopy.Desktop.Updates;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Desktop.Tests;

public sealed class MainWindowTests
{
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
            _events.Writer.TryWrite(AgentEvent.TurnCompleted(false, string.Empty));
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
            return Task.FromResult<IAgentSession>(new TestSession());
        }
    }

    private sealed class TestEngine : IEngine
    {
        private readonly List<string> _calls;
        private readonly Queue<EngineResult> _openResults;
        private TaskCompletionSource<EngineResult> _change;
        private Task _closing;
        private bool _isUnsaved;

        public string Name => "Engine";
        public ImmutableArray<EngineCommand> Commands => [new EngineCommand("play", "Run the game")];
        public string Icon => "M0,0 L16,16";
        public List<string> Calls => _calls;
        public Queue<EngineResult> OpenResults => _openResults;

        public TestEngine()
        {
            _calls = [];
            _openResults = new Queue<EngineResult>();
            _change = new TaskCompletionSource<EngineResult>();
            _closing = Task.CompletedTask;
        }

        public void Crash()
        {
            Change(EngineResult.Closed());
        }

        public void Change(EngineResult result)
        {
            var change = _change;
            _change = new TaskCompletionSource<EngineResult>();
            change.SetResult(result);
        }

        public void SetUnsaved()
        {
            _isUnsaved = true;
        }

        public bool Supports(string directory)
        {
            return true;
        }

        public string? FindGameIcon(string directory)
        {
            var path = Path.Combine(directory, "icon.png");
            return File.Exists(path) ? path : null;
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
            _calls.Add($"open {Path.GetFileName(directory)} {answer}".TrimEnd());
            return Task.FromResult(_openResults.TryDequeue(out var result) ? result : EngineResult.Open());
        }

        public Task<string> RunAsync(string directory, string command, CancellationToken cancellationToken)
        {
            return Task.FromResult($"Engine ran {command}.");
        }

        public Task<EngineResult> WaitAsync(string directory, EngineStatus known, CancellationToken cancellationToken)
        {
            return _change.Task.WaitAsync(cancellationToken);
        }

        public Task AnswerAsync(string directory, string answer, CancellationToken cancellationToken)
        {
            _calls.Add($"answer {answer}");
            Change(EngineResult.Open());
            return Task.CompletedTask;
        }

        public void HoldClosing(Task closing)
        {
            _closing = closing;
        }

        public async Task<EngineResult> CloseAsync(string directory, string answer, CancellationToken cancellationToken)
        {
            await _closing;
            _calls.Add($"close {Path.GetFileName(directory)} {answer}".TrimEnd());
            _isUnsaved &= answer.Length == 0;
            return _isUnsaved ? Ask("A.unity", EngineChoiceKind.Answer, "Close without saving", "discard") : EngineResult.Closed();
        }
    }

    private sealed class TestHandler : HttpMessageHandler
    {
        private static readonly byte[] s_file = [1, 2, 3];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var releases = $$"""[{"tag_name":"v0.5.0","draft":false,"html_url":"https://github.com/page","assets":[{"name":"new.zip","digest":"sha256:{{Convert.ToHexString(SHA256.HashData(s_file))}}","browser_download_url":"https://github.com/new.zip"}]}]""";
            return Task.FromResult(new HttpResponseMessage { Content = request.RequestUri == ReleaseFeed.Address ? new StringContent(releases) : new ByteArrayContent(s_file) });
        }
    }

    private sealed class TestInstaller : IUpdateInstaller
    {
        private bool _isInstalled;

        public string FileEnding => ".zip";
        public bool IsInstalled => _isInstalled;

        public Task PrepareAsync(string file, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public void Install()
        {
            _isInstalled = true;
        }

        public void CleanUp()
        {
        }
    }

    private static EngineResult Ask(string details, EngineChoiceKind kind, string label, string value)
    {
        return EngineResult.Question("What now?", details, [new EngineChoice(kind, label, value)]);
    }

    private static Task RunAsync(Func<string, TestEngine, Task> test)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
            Directory.CreateDirectory(Path.Combine(root, "One"));
            Directory.CreateDirectory(Path.Combine(root, "Two"));
            await test(root, new TestEngine());
            Directory.Delete(root, recursive: true);
        });
    }

    private static MainWindow Open(string root, TestEngine engine, string? directory, Updater? updater = null)
    {
        var window = new MainWindow([new TestAgent()], [engine], _ => null, Path.Combine(root, "data"), new IPEndPoint(IPAddress.Loopback, 0), updater ?? new Updater(Path.Combine(root, "data"), default, new HttpClient(), null, TimeProvider.System), null, TimeProvider.System, directory, new HttpClient(new TestHandler()));
        window.Show();
        return window;
    }

    private static void MakeWritable(string root)
    {
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
    }

    private static double RightOf(Window window, string label)
    {
        var button = window.GetLogicalDescendants().OfType<Button>().Single(b => b.IsShown() && AutomationProperties.GetName(b) == label);
        return button.TranslatePoint(new Point(button.Bounds.Width, 0), window)!.Value.X;
    }

    private static bool IsInView(WorkspaceTab tab, ScrollViewer scroller)
    {
        return tab.Bounds.Left >= scroller.Offset.X - 1 && tab.Bounds.Right <= scroller.Offset.X + scroller.Viewport.Width + 1;
    }

    private static async Task CloseAsync(Window window)
    {
        var isClosed = false;
        window.Closed += (_, _) => isClosed = true;
        window.Close();
        ConfirmIfAsked(window, "Quit");
        await WaitForAsync(() => isClosed);
    }

    private static void ConfirmIfAsked(Window window, string label)
    {
        if (window.GetLogicalDescendants().OfType<Button>().Any(b => b.IsShown() && (Equals(b.Content, label) || AutomationProperties.GetName(b) == label)))
        {
            Click(window, label);
        }
    }

    private static void ChooseInMenu(Window window, string label)
    {
        if (!window.GetLogicalDescendants().OfType<ComputersMenu>().Single().IsShown())
        {
            Click(window, "Computers");
        }

        ClickItem(window.GetLogicalDescendants().OfType<ComputersMenu>().Single(), label);
        window.UpdateLayout();
    }

    private static void ClickItem(ILogical parent, string label)
    {
        parent.GetLogicalDescendants().OfType<Button>()
            .Single(b => b.IsShown() && b.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == label))
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    private static async Task<string> CopyLinkAsync(Window window)
    {
        ChooseInMenu(window, $"Use {ThisComputer.LabelInText} from another device…");
        window.GetLogicalDescendants().OfType<ToggleSwitch>().Single(static button => button.Name == "AccessSwitch").IsChecked = true;
        await WaitForAsync(() => IsShown(window, "It works once"));
        Click(window, "Copy link for a computer");
        await WaitForAsync(() => IsShown(window, "Copied."));
        return await window.Clipboard!.TryGetTextAsync() ?? string.Empty;
    }

    private static void Connect(Window window, string link)
    {
        ChooseInMenu(window, "Connect to another computer…");
        window.GetLogicalDescendants().OfType<TextBox>().Single(static box => box.Name == "LinkBox" && box.IsShown()).Text = link;
        Click(window, "Connect");
    }

    private static List<string> Tabs(Window window)
    {
        return [.. window.GetLogicalDescendants().OfType<WorkspaceTab>().Select(tab => tab.View.Workspace.Info.Name)];
    }

    private static bool IsShown(ILogical window, string text)
    {
        return window.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.IsShown() && t.Text?.Contains(text) == true);
    }

    private static void Click(ILogical parent, string label)
    {
        parent.GetLogicalDescendants().OfType<Button>().Single(b => b.IsShown() && (Equals(b.Content, label) || AutomationProperties.GetName(b) == label)).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    private static void Choose(Window window, string directory)
    {
        window.GetLogicalDescendants().OfType<Button>()
            .Single(b => b.IsShown() && b.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text?.EndsWith(directory) == true && t.FontSize == 11))
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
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

    [Fact]
    public Task Access_WhenOpenedAgain_ShowsANewCode()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            var first = await CopyLinkAsync(window);
            Click(window, "Close settings");

            ChooseInMenu(window, $"Use {ThisComputer.LabelInText} from another device…");

            Assert.True(window.GetLogicalDescendants().OfType<QrCodeView>().Single().IsShown());
            Assert.True(IsShown(window, "Point the camera"));
            Click(window, "Copy link for a computer");
            await WaitForAsync(() => IsShown(window, "Copied."));
            Assert.NotEqual(first, await window.Clipboard!.TryGetTextAsync());
            Assert.False(window.GetLogicalDescendants().OfType<QrCodeView>().Single().IsShown());
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Access_WhenOff_ShowsNoCode()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));

            ChooseInMenu(window, $"Use {ThisComputer.LabelInText} from another device…");

            Assert.False(window.GetLogicalDescendants().OfType<QrCodeView>().Single().IsShown());
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task About_ChosenTwice_OpensOneWindowThatClosesWithCanopy()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));

            window.ShowAbout();
            window.ShowAbout();

            var about = Assert.IsType<AboutWindow>(Assert.Single(window.OwnedWindows));
            Assert.True(IsShown(about, "Made by Grove Games"));
            await CloseAsync(window);
            Assert.False(about.IsVisible);
        });
    }

    [Fact]
    public Task Settings_ClosedWithEscape_LeavesTheTabsAsTheyWere()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));

            Click(window, "Settings");
            Assert.True(IsShown(window, "Updates"));
            Assert.True(IsShown(window, "Privacy policy"));
            Assert.False(IsShown(window, "Your devices"));
            Click(window, "Other devices");
            Assert.False(IsShown(window, "Updates"));

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(IsShown(window, "Settings"));
            Assert.True(window.GetLogicalDescendants().OfType<WorkspaceTab>().Single().IsShown());
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Settings_PressedOutside_CloseButNotInside()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            Click(window, "Settings");
            window.UpdateLayout();
            window.CaptureRenderedFrame()?.Dispose();

            window.MouseDown(new Point(window.Width / 2, window.Height / 2), MouseButton.Left);
            window.MouseUp(new Point(window.Width / 2, window.Height / 2), MouseButton.Left);
            Assert.True(IsShown(window, "Updates"));

            window.MouseDown(new Point(8, window.Height / 2), MouseButton.Left);
            Assert.False(IsShown(window, "Updates"));
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Settings_CheckForUpdates_FindsOneAndOffersIt()
    {
        return RunAsync(async (root, engine) =>
        {
            var updater = new Updater(Path.Combine(root, "data"), new AppVersion(new Version(0, 4, 0), false), new HttpClient(new TestHandler()), new TestInstaller(), TimeProvider.System);
            var window = Open(root, engine, Path.Combine(root, "One"), updater);

            window.CheckForUpdates();
            await WaitForAsync(() => IsShown(window, "0.5.0 is available."));

            window.GetLogicalDescendants().OfType<GeneralPage>().Single().GetLogicalDescendants().OfType<Button>().Single(static button => button.IsShown() && Equals(button.Content, "Update")).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(IsShown(window, "Update to"));
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Update_Confirmed_ClosesTheEngineAndInstallsIt()
    {
        return RunAsync(async (root, engine) =>
        {
            var installer = new TestInstaller();
            var updater = new Updater(Path.Combine(root, "data"), new AppVersion(new Version(0, 4, 0), false), new HttpClient(new TestHandler()), installer, TimeProvider.System);
            var window = Open(root, engine, Path.Combine(root, "One"), updater);
            var isClosed = false;
            window.Closed += (_, _) => isClosed = true;
            await WaitForAsync(() => engine.Calls.Count > 0);
            updater.Start();
            await WaitForAsync(() => window.GetLogicalDescendants().OfType<Button>().Any(static button => button.IsShown() && Equals(button.Content, "Update")));

            Click(window, "Update");
            Assert.True(IsShown(window, "0.5.0?"));
            Click(window, "Update and restart");
            await WaitForAsync(() => isClosed);
            updater.Install();

            Assert.Contains("close One", engine.Calls);
            Assert.True(installer.IsInstalled);
        });
    }

    [Fact]
    public Task Start_FirstTime_AsksForAProject()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, null);

            Assert.Empty(Tabs(window));
            Assert.True(IsShown(window, "Each tab has its own"));
            Assert.Empty(engine.Calls);
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Tabs_AfterARestart_ComeBackAndOpenTheirEngineWhenLookedAt()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            await CloseAsync(window);
            window = Open(root, engine, Path.Combine(root, "Two"));
            Assert.Equal(["One", "Two"], Tabs(window));
            await CloseAsync(window);
            engine.Calls.Clear();

            window = Open(root, engine, null);
            await WaitForAsync(() => engine.Calls.Count > 0);
            Assert.Equal(["One", "Two"], Tabs(window));
            Assert.Equal(["open Two"], engine.Calls);

            await CloseAsync(window);
            Assert.Equal(["open Two", "close Two"], engine.Calls);
        });
    }

    [Fact]
    public Task Tabs_ThatDoNotFit_ScrollAndKeepTheButtonsInTheWindow()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            await CloseAsync(window);
            window = Open(root, engine, Path.Combine(root, "Two"));
            var tabs = window.GetLogicalDescendants().OfType<WorkspaceTab>().ToList();
            var scroller = tabs[0].FindLogicalAncestorOfType<ScrollViewer>()!;
            window.Width = 1280;
            await WaitForAsync(() => scroller.Bounds.Width > 0 && RightOf(window, "New tab") < 640);

            tabs[0].View.Workspace.Rename("A title that is much too long for a small window");
            tabs[1].View.Workspace.Rename("Another title that is too long for a small window");
            window.Width = 640;
            await WaitForAsync(() => scroller.Extent.Width > scroller.Viewport.Width && IsInView(tabs[1], scroller));
            Assert.InRange(RightOf(window, "New tab"), 1, 640);
            Assert.InRange(RightOf(window, "Settings"), 1, 640);
            Assert.False(IsInView(tabs[0], scroller));

            window.KeyPress(Key.D1, OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control, PhysicalKey.Digit1, "1");
            await WaitForAsync(() => IsInView(tabs[0], scroller));
            Assert.Equal(0, scroller.Offset.X);

            window.MouseWheel(scroller.TranslatePoint(new Point(20, 10), window)!.Value, new Vector(0, -1));
            Assert.True(scroller.Offset.X > 0);
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Tab_Title_IsTheTopicUntilItIsRenamed()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            await WaitForAsync(() => IsShown(window, "Engine is ready"));
            var tab = window.GetLogicalDescendants().OfType<WorkspaceTab>().Single();
            Assert.True(IsShown(tab, "One"));

            await tab.View.Workspace.AskAsync("Add a menu\nwith a play button");
            Assert.True(IsShown(tab, "Add a menu"));
            Assert.False(IsShown(tab, "One"));

            tab.StartRename();
            var editor = tab.GetLogicalDescendants().OfType<TextBox>().Single();
            editor.Text = "Menu";
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            Assert.Equal("Menu", tab.View.Workspace.State.Title);
            Assert.True(IsShown(tab, "Menu"));

            tab.StartRename();
            editor.Text = "Something else";
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.Equal("Menu", tab.View.Workspace.State.Title);
            await CloseAsync(window);

            window = Open(root, engine, null);
            Assert.True(IsShown(window.GetLogicalDescendants().OfType<WorkspaceTab>().Single(), "Menu"));
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Tab_Icon_IsTheGamesOwnOrTheEngines()
    {
        return RunAsync(async (root, engine) =>
        {
            await File.WriteAllBytesAsync(Path.Combine(root, "One", "icon.png"), Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
            await File.WriteAllTextAsync(Path.Combine(root, "Two", "icon.png"), "not an image");
            var window = Open(root, engine, Path.Combine(root, "One"));
            Click(window, "New tab");
            await CloseAsync(window);
            window = Open(root, engine, Path.Combine(root, "Two"));
            var tabs = window.GetLogicalDescendants().OfType<WorkspaceTab>().ToList();

            await WaitForAsync(() => tabs[0].GetLogicalDescendants().OfType<Image>().Any());
            Assert.Single(tabs[1].GetLogicalDescendants().OfType<Avalonia.Controls.Shapes.Path>(), static path => path.FindLogicalAncestorOfType<Button>() is null);
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Close_Tab_ClosesItsEngineAndKeepsTheProjectInRecent()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            await WaitForAsync(() => IsShown(window, "Engine is ready"));

            Click(window.GetLogicalDescendants().OfType<WorkspaceTab>().Single(), "Close tab");

            await WaitForAsync(() => Tabs(window).Count == 0);
            Assert.Equal(["open One", "close One"], engine.Calls);
            Choose(window, "One");
            await WaitForAsync(() => Tabs(window).SequenceEqual(["One"]));
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Close_UnsavedChanges_AsksFirst()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            await WaitForAsync(() => IsShown(window, "Engine is ready"));
            engine.SetUnsaved();

            Click(window.GetLogicalDescendants().OfType<WorkspaceTab>().Single(), "Close tab");
            await WaitForAsync(() => IsShown(window, "A.unity"));
            Assert.Equal(["One"], Tabs(window));

            Click(window, "Close without saving");
            await WaitForAsync(() => Tabs(window).Count == 0);
            Assert.Equal("close One discard", engine.Calls[^1]);
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Quit_Cancelled_LeavesTheEngineAlone()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            await WaitForAsync(() => IsShown(window, "Engine is ready"));

            window.Close();
            Assert.True(IsShown(window, "Quit Canopy?"));
            Click(window, "Cancel");

            Assert.True(IsShown(window, "Engine is ready"));
            Assert.Equal(["One"], Tabs(window));
            Assert.Equal(["open One"], engine.Calls);
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Quit_UnsavedChanges_GoesOnAfterTheAnswerAndKeepsTheTab()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            var isClosed = false;
            window.Closed += (_, _) => isClosed = true;
            await WaitForAsync(() => IsShown(window, "Engine is ready"));
            engine.SetUnsaved();

            window.Close();
            Click(window, "Quit");
            await WaitForAsync(() => IsShown(window, "A.unity"));
            Assert.False(IsShown(window, "Closing your engines…"));
            Click(window, "Close without saving");

            await WaitForAsync(() => isClosed);
            Assert.Equal(["open One", "close One", "close One discard"], engine.Calls);
            window = Open(root, engine, null);
            Assert.Equal(["One"], Tabs(window));
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Quit_SlowEngine_SaysWhatItWaitsFor()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            var closing = new TaskCompletionSource();
            var isClosed = false;
            window.Closed += (_, _) => isClosed = true;
            await WaitForAsync(() => IsShown(window, "Engine is ready"));
            engine.HoldClosing(closing.Task);

            window.Close();
            Click(window, "Quit");
            Assert.True(IsShown(window, "Closing your engines…"));

            closing.SetResult();
            await WaitForAsync(() => isClosed);
        });
    }

    [Fact]
    public Task Open_ProjectWithoutGitThatIsAlreadyOpen_OffersItsTab()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            Click(window, "New tab");
            Choose(window, "One");
            await WaitForAsync(() => IsShown(window, "One is already open"));

            Click(window, "Cancel");
            Assert.False(IsShown(window, "One is already open"));
            Choose(window, "One");
            await WaitForAsync(() => IsShown(window, "One is already open"));
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.False(IsShown(window, "One is already open"));
            Choose(window, "One");
            await WaitForAsync(() => IsShown(window, "One is already open"));
            Click(window, "Go to its tab");
            Assert.Equal(["One"], Tabs(window));
            Assert.False(IsShown(window, "already open"));
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task SetUpGit_WhenASecondTabIsWanted_MakesItPossible()
    {
        return RunAsync(async (root, engine) =>
        {
            var game = Path.Combine(root, "One");
            await File.WriteAllTextAsync(Path.Combine(game, "a.txt"), "a", TestContext.Current.CancellationToken);
            var window = Open(root, engine, game);
            Click(window, "New tab");
            Choose(window, "One");
            await WaitForAsync(() => IsShown(window, "One is already open"));

            Click(window, "Set up git");
            await WaitForAsync(() => IsShown(window, "Git is set up"));
            Assert.Equal(["One"], Tabs(window));

            Click(window, "OK");
            Choose(window, "One");
            await WaitForAsync(() => Tabs(window).Count == 2);

            Assert.Contains("github/gitignore/blob/main/Unity.gitignore", await File.ReadAllTextAsync(Path.Combine(game, ".gitignore"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
            await CloseAsync(window);
            MakeWritable(root);
        });
    }

    [Fact]
    public Task Connect_ToAnotherComputer_IsAskedOverTheTab()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            ChooseInMenu(window, "Connect to another computer…");
            Assert.True(IsShown(window, "Engine is ready"));
            Assert.True(window.GetLogicalDescendants().OfType<TextBox>().Single(static box => box.Name == "LinkBox").IsShown());

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.False(window.GetLogicalDescendants().OfType<TextBox>().Single(static box => box.Name == "LinkBox").IsShown());
            Assert.Equal(["One"], Tabs(window));
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task SetUpGit_BelowTheChat_AsksFirst()
    {
        return RunAsync(async (root, engine) =>
        {
            var game = Path.Combine(root, "One");
            var window = Open(root, engine, game);
            Click(window, "Set up git");
            Assert.True(IsShown(window, "Set up git for One?"));
            Assert.False(Path.Exists(Path.Combine(game, ".git")));

            Click(window, "Set up");
            await WaitForAsync(() => !IsShown(window, "Set up git") && !IsShown(window, "Setting up git…"));

            Assert.True(File.Exists(Path.Combine(game, ".git", "HEAD")));
            await CloseAsync(window);
            MakeWritable(root);
        });
    }

    [Fact]
    public Task Open_GoToItsTabBeforeTheFirstLayout_HidesTheQuestion()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            Click(window, "New tab");
            Choose(window, "One");
            await WaitForAsync(() => IsShown(window, "already open"));
            Click(window, "Go to its tab");

            Assert.False(IsShown(window, "already open"));
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Engine_Crashes_OpensAgainUntilItKeepsCrashing()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));

            for (var i = 1; i < 3; i++)
            {
                await WaitForAsync(() => IsShown(window, "Engine is ready"));
                engine.Crash();
                await WaitForAsync(() => engine.Calls.Count == i + 1);
            }

            await WaitForAsync(() => IsShown(window, "Engine is ready"));
            engine.Crash();
            await WaitForAsync(() => IsShown(window, "keeps stopping"));
            Assert.Equal(["open One", "open One", "open One"], engine.Calls);

            Click(window, "Try again");
            await WaitForAsync(() => IsShown(window, "Engine is ready"));
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Question_AskAgent_OpensAgainWhenTheAgentIsDone()
    {
        return RunAsync(async (root, engine) =>
        {
            engine.OpenResults.Enqueue(Ask("A.cs(1,1)", EngineChoiceKind.AskAgent, "Ask to fix them", "Fix A.cs"));
            var window = Open(root, engine, Path.Combine(root, "One"));
            await WaitForAsync(() => IsShown(window, "A.cs(1,1)"));

            Click(window, "Ask to fix them");

            await WaitForAsync(() => IsShown(window, "Engine is ready"));
            Assert.Equal(["open One", "open One"], engine.Calls);
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Question_AskAgentWhileTheEngineIsOpen_AnswersWhenTheAgentIsDone()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            await WaitForAsync(() => IsShown(window, "Engine is ready"));
            engine.Change(Ask("null in Player", EngineChoiceKind.AskAgent, "Ask to fix it", "Fix Player"));
            await WaitForAsync(() => IsShown(window, "null in Player"));

            Click(window, "Ask to fix it");

            await WaitForAsync(() => engine.Calls.Count == 2);
            Assert.Equal(["open One", "answer"], engine.Calls.Select(call => call.TrimEnd()));
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Question_Answered_ReachesTheEngineOnce()
    {
        return RunAsync(async (root, engine) =>
        {
            engine.OpenResults.Enqueue(Ask("Old.cs", EngineChoiceKind.Answer, "Go on", "yes"));
            var window = Open(root, engine, Path.Combine(root, "One"));
            await WaitForAsync(() => IsShown(window, "Old.cs"));
            var view = window.GetLogicalDescendants().OfType<WorkspaceTab>().Single().View;
            Assert.True(view.Workspace.State.NeedsAnswer);

            Click(window, "Go on");

            await WaitForAsync(() => IsShown(window, "Engine is ready"));
            Assert.False(view.Workspace.State.NeedsAnswer);
            engine.Crash();
            await WaitForAsync(() => engine.Calls.Count == 3);
            Assert.Equal(["open One", "open One yes", "open One"], engine.Calls);
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Question_WhileTheEngineIsOpen_IsAnsweredWithoutOpeningAgain()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, Path.Combine(root, "One"));
            await WaitForAsync(() => IsShown(window, "Engine is ready"));

            engine.Change(Ask("Update A.cs?", EngineChoiceKind.Answer, "No", "7 1"));
            await WaitForAsync(() => IsShown(window, "Update A.cs?"));
            Click(window, "No");

            await WaitForAsync(() => IsShown(window, "Engine is ready"));
            Assert.Equal(["open One", "answer 7 1"], engine.Calls);
            await CloseAsync(window);
        });
    }

    [Fact]
    public Task Computers_PairedByLink_AreSwitchedInTheMenu()
    {
        return RunAsync(async (root, engine) =>
        {
            var mac = Open(root, engine, null);
            var notebook = Open(Path.Combine(root, "notebook"), new TestEngine(), Path.Combine(root, "One"));
            var link = await CopyLinkAsync(mac);

            Connect(notebook, link);
            await WaitForAsync(() => IsShown(mac, $"Allow “{ThisComputer.Name[..Math.Min(ThisComputer.Name.Length, 40)]}”?"));
            Click(mac, "Allow");
            await WaitForAsync(() => IsShown(notebook, "Open a project on"));
            Assert.False(IsShown(notebook, "Engine is ready"));
            Assert.Empty(Tabs(notebook));
            await WaitForAsync(() => IsShown(mac, "Connected now"));

            ChooseInMenu(notebook, ThisComputer.Label);
            Assert.True(notebook.GetLogicalDescendants().OfType<WorkspaceTab>().Single().IsShown());
            Assert.False(IsShown(notebook, "Open a project on"));
            ChooseInMenu(notebook, ThisComputer.Name);

            Click(mac, "Remove");
            await WaitForAsync(() => IsShown(notebook, "This computer was removed there."));
            Click(notebook, "Remove this computer");
            Assert.True(notebook.GetLogicalDescendants().OfType<WorkspaceTab>().Single().IsShown());

            await CloseAsync(notebook);
            await CloseAsync(mac);
        });
    }

    [Fact]
    public Task Connect_NotAllowed_SaysSo()
    {
        return RunAsync(async (root, engine) =>
        {
            var mac = Open(root, engine, null);
            var notebook = Open(Path.Combine(root, "notebook"), new TestEngine(), null);

            Connect(notebook, "https://example.com");
            Assert.True(IsShown(notebook, "This is not a Canopy link."));
            Connect(notebook, await CopyLinkAsync(mac));
            await WaitForAsync(() => IsShown(mac, "Allow “"));
            Click(mac, "Don't allow");

            await WaitForAsync(() => IsShown(notebook, "The other computer did not allow it."));
            Assert.False(IsShown(mac, "Devices"));
            await CloseAsync(notebook);
            await CloseAsync(mac);
        });
    }

    [Fact]
    public Task Connect_Cancelled_TakesTheQuestionAway()
    {
        return RunAsync(async (root, engine) =>
        {
            var mac = Open(root, engine, null);
            var notebook = Open(Path.Combine(root, "notebook"), new TestEngine(), null);
            Connect(notebook, await CopyLinkAsync(mac));
            Assert.True(IsShown(notebook, "Connecting…"));
            Assert.False(IsShown(notebook, "copy a link"));
            await WaitForAsync(() => IsShown(mac, "Allow “"));
            await WaitForAsync(() => IsShown(notebook, "Now allow it there"));

            Click(notebook, "Cancel");

            Assert.True(IsShown(notebook, "Each tab has its own"));
            await WaitForAsync(() => !IsShown(mac, "Allow “"));
            Assert.False(IsShown(mac, "Devices"));
            await CloseAsync(notebook);
            await CloseAsync(mac);
        });
    }

    [Fact]
    public Task Settings_WithMotion_AreGoneAtTheEnd()
    {
        return RunAsync(async (root, engine) =>
        {
            var window = Open(root, engine, null);
            Motion.SetCurrent(window, new Motion(TimeProvider.System, static () => true));
            var panel = window.GetLogicalDescendants().OfType<Border>().Single(static border => border.Name == "SettingsPanel");
            Click(window, "Settings");
            Assert.True(panel.IsVisible);

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);

            Assert.False(panel.IsHitTestVisible);
            await WaitForAsync(() =>
            {
                window.CaptureRenderedFrame();
                return !panel.IsVisible;
            });
            await CloseAsync(window);
        });
    }
}
