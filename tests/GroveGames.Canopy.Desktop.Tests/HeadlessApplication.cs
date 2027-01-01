using Avalonia;
using Avalonia.Headless;

namespace GroveGames.Canopy.Desktop.Tests;

public static class HeadlessApplication
{
    private static readonly HeadlessUnitTestSession s_session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApplication));

    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<CanopyApplication>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    public static async Task RunAsync(Func<Task> test)
    {
        await s_session.Dispatch(
            async () =>
            {
                await test();
                return true;
            },
            TestContext.Current.CancellationToken);
    }
}
