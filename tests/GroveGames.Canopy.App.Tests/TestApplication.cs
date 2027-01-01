using Avalonia;
using Avalonia.Styling;

namespace GroveGames.Canopy.App.Tests;

public sealed class TestApplication : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new Theme());
    }
}
