using Avalonia;
using Avalonia.Headless;
using Avalonia.Styling;
using GroveGames.Canopy.App;

namespace DotnetBenchmark;

public sealed class BenchmarkApplication : Application
{
    private static readonly HeadlessUnitTestSession s_session = HeadlessUnitTestSession.StartNew(typeof(BenchmarkApplication));

    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<BenchmarkApplication>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    // Every benchmark has a thread of its own, but the interface has only one.
    public static void Run(Action action)
    {
        s_session.Dispatch(action, CancellationToken.None).GetAwaiter().GetResult();
    }

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new Theme());
    }
}
