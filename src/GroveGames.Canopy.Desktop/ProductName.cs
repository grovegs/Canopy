namespace GroveGames.Canopy.Desktop;

internal static class ProductName
{
#if DEVELOPMENT_VERSION
    public const string Value = "Canopy Dev";
#else
    public const string Value = "Canopy";
#endif
}
