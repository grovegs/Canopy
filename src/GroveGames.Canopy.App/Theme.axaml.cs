using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace GroveGames.Canopy.App;

// How every Canopy looks, on a computer and on a phone.
public sealed class Theme : Styles
{
    public Theme()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
