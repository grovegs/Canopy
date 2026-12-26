using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using SvcSystems.UI.Terminal;

namespace TerminalSpike;

// Usage: TerminalSpike [--cwd DIR] [-- COMMAND ARGS...]   (default: the login shell)
public static class Program
{
    public static string[] Command { get; private set; } = [];

    public static string Directory { get; private set; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static bool UseInputMethod { get; private set; } = true;

    public static string? SelfTest { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--cwd" && i + 1 < args.Length)
            {
                Directory = args[++i];
            }
            else if (args[i] == "--no-ime")
            {
                UseInputMethod = false;
            }
            else if (args[i] == "--selftest" && i + 1 < args.Length)
            {
                SelfTest = args[++i];
            }
            else if (args[i] == "--")
            {
                Command = args[(i + 1)..];
                break;
            }
        }

        if (Command.Length == 0)
        {
            Command = [Environment.GetEnvironmentVariable("SHELL") ?? "/bin/zsh", "-l"];
        }

        return AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace().StartWithClassicDesktopLifetime(args);
    }
}

public class App : Application
{
    public override void Initialize()
    {
        Name = "Canopy Terminal Spike";
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Styles.Add(new TerminalTheme());

        // The xterm default blue (#000080) is unreadable on a dark background.
        Resources["SvcSystems.UI.TerminalColor4"] = new SolidColorBrush(Color.FromRgb(0x4d, 0x8d, 0xff));
        Resources["SvcSystems.UI.TerminalColor12"] = new SolidColorBrush(Color.FromRgb(0x82, 0xb1, 0xff));
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }
}

public sealed class MainWindow : Window
{
    public MainWindow()
    {
        Title = "Canopy – Terminal Spike";
        Width = 1280;
        Height = 760;

        var pane = new TerminalPane(Program.Command[0], Program.Command[1..], Program.Directory);
        var game = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x0c, 0x0d, 0x10)),
            Child = new TextBlock
            {
                Text = "Game view (spike 2)",
                Foreground = Brushes.Gray,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var splitter = new GridSplitter { Width = 5, Background = new SolidColorBrush(Color.FromRgb(0x2a, 0x2d, 0x35)) };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,Auto,3*") };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(pane, 2);
        grid.Children.Add(game);
        grid.Children.Add(splitter);
        grid.Children.Add(pane);
        Content = grid;

        pane.StatusChanged += status => Title = $"Canopy – Terminal Spike – {status}";
        Opened += async (_, _) =>
        {
            pane.Terminal.Focus();
            if (Program.SelfTest is { } file)
            {
                await MacSelfTest.RunAsync(TryGetPlatformHandle()!.Handle, pane, file);
                Close();
            }
        };
        Closed += (_, _) => pane.Session?.Dispose();
    }
}
