using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Threading;
using TerminalSpike;

namespace GameViewSpike;

// Usage: GameViewSpike [--probe DIR] [--cwd DIR] [-- COMMAND ARGS...]
internal static class Program
{
    public static string? Probe { get; private set; }

    public static string[] Command { get; private set; } = [Environment.GetEnvironmentVariable("SHELL") ?? "/bin/zsh", "-l"];

    public static string Directory { get; private set; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    [STAThread]
    public static int Main(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--probe": Probe = args[++i]; break;
                case "--cwd": Directory = args[++i]; break;
                case "--": Command = args[(i + 1)..]; i = args.Length; break;
            }
        }

        return AppBuilder.Configure<GameApp>()
            .UsePlatformDetect()
            .With(new AvaloniaNativePlatformOptions { RenderingMode = [AvaloniaNativeRenderingMode.Metal] })
            .LogToTrace()
            .StartWithClassicDesktopLifetime(args);
    }
}

internal sealed class GameApp : App
{
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new GameWindow();
        }
    }
}

internal sealed class GameWindow : Window
{
    public GameWindow()
    {
        Title = "Canopy – Game View Spike";
        Width = 1500;
        Height = 820;
        var link = new GameLink();
        var view = new GameView(link);
        var pane = new TerminalPane(Program.Command[0], Program.Command[1..], Program.Directory);
        var splitter = new GridSplitter { Width = 5, Background = new SolidColorBrush(Color.FromRgb(0x2a, 0x2d, 0x35)) };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,Auto,2*") };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(pane, 2);
        grid.Children.AddRange([view, splitter, pane]);
        Content = grid;

        var shown = 0;
        view.FrameShown += (_, _) => shown++;
        DispatcherTimer.Run(
            () =>
            {
                Title = $"Canopy – Game View Spike – {view.Info} – {shown} FPS";
                shown = 0;
                return true;
            },
            TimeSpan.FromSeconds(1));
        Opened += async (_, _) =>
        {
            pane.Terminal.Focus();
            if (Program.Probe is { } output)
            {
                await new Probe(this, view, link, pane, output).RunAsync();
                Close();
            }
        };
        Closed += (_, _) =>
        {
            pane.Session?.Dispose();
            link.QuitEditor();
            link.Dispose();
        };
    }
}
