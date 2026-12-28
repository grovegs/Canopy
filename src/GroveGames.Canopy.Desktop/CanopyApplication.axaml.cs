using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using GroveGames.Canopy.Desktop.Updates;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Agents.Acp;
using GroveGames.Canopy.Host.Agents.Claude;
using GroveGames.Canopy.Host.Engines.Godot;
using GroveGames.Canopy.Host.Engines.Html;
using GroveGames.Canopy.Host.Engines.Unity;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Server;

namespace GroveGames.Canopy.Desktop;

public sealed class CanopyApplication : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Name = ProductName.Value;
        var about = new NativeMenuItem($"About {ProductName.Value}");
        about.Click += (_, _) => ShowAbout();
        NativeMenu.SetMenu(this, new NativeMenu { Items = { about } });
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var arguments = desktop.Args ?? [];
            var data = Project.DefaultDataDirectory;
            var updater = Updater.CreateForThisApp(data, TimeProvider.System);
            desktop.MainWindow = new MainWindow(CreateAgents(), [new HtmlEngine(data, TimeProvider.System), new GodotEngine(data, Environment.GetEnvironmentVariable("CANOPY_GODOT"), TimeProvider.System), new UnityCli(data, TimeProvider.System)], CreateGameLink, data, RemoteServer.DefaultEndPoint, updater, TimeProvider.System, arguments.Length > 0 ? arguments[0] : null);
            desktop.Exit += (_, _) => updater.Install();
            updater.Start();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ShowAbout()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: MainWindow window })
        {
            window.ShowAbout();
        }
    }

    private static ImmutableArray<IAgent> CreateAgents()
    {
        return
        [
            new ClaudeAgent(Environment.GetEnvironmentVariable("CANOPY_CLAUDE")),
            new AcpAgent(AcpAgentInfo.Codex, Environment.GetEnvironmentVariable("CANOPY_CODEX"), TimeProvider.System),
            new AcpAgent(AcpAgentInfo.Antigravity, Environment.GetEnvironmentVariable("CANOPY_ANTIGRAVITY"), TimeProvider.System),
            new AcpAgent(AcpAgentInfo.Grok, Environment.GetEnvironmentVariable("CANOPY_GROK"), TimeProvider.System),
        ];
    }

    private static GameLink? CreateGameLink(Project project)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return null;
        }

        try
        {
            return new GameLink(project.SocketPath, new MacSurfacePort(project.SurfaceService));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
