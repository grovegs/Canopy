namespace GroveGames.Canopy.App;

internal static class ThisComputer
{
    public static string Label => OperatingSystem.IsMacOS() ? "This Mac" : "This computer";
    public static string LabelInText => OperatingSystem.IsMacOS() ? "this Mac" : "this computer";
    public static string Name => Environment.MachineName.Split('.')[0];
}
