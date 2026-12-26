using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using GroveGames.Canopy.Host.Agents.Claude;
using GroveGames.Canopy.Host.Engines.Html;
using GroveGames.Canopy.Host.Engines.Unity;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Desktop;

public sealed class CanopyApplication : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var arguments = desktop.Args ?? [];
            var agent = new ClaudeAgent(Environment.GetEnvironmentVariable("CANOPY_CLAUDE"));
            var data = Project.DefaultDataDirectory;
            desktop.MainWindow = new MainWindow(agent, [new HtmlEngine(data, TimeProvider.System), new UnityCli(data, TimeProvider.System)], CreateGameLink, data, RemoteServer.DefaultEndPoint, TimeProvider.System, arguments.Length > 0 ? arguments[0] : null);
        }

        base.OnFrameworkInitializationCompleted();
    }

    // A second Canopy cannot take over the surface service of the same project, so it opens that one without a game view.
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
