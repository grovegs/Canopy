namespace GroveGames.Canopy.Desktop;

internal static class ThisComputer
{
    // How the user sees it here, and how other computers show it.
    public static string Label => OperatingSystem.IsMacOS() ? "This Mac" : "This computer";
    public static string LabelInText => OperatingSystem.IsMacOS() ? "this Mac" : "this computer";
    public static string Name => Environment.MachineName.Split('.')[0];
}
