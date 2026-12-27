using Avalonia;

namespace GroveGames.Canopy.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (OperatingSystem.IsMacOS())
        {
            MacDisplay.WaitUntilOn();
            MacText.UseTrueWeight();
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<CanopyApplication>()
            .UsePlatformDetect()
            .With(new AvaloniaNativePlatformOptions { RenderingMode = [AvaloniaNativeRenderingMode.Metal, AvaloniaNativeRenderingMode.OpenGl] })
            .LogToTrace();
    }
}
