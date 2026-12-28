using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace GroveGames.Canopy.App;

public sealed class Theme : Styles
{
    public Theme()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
