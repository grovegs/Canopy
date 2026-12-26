using Avalonia.Input;
using SvcSystems.UI.Terminal;

namespace GroveGames.Canopy.Desktop.Terminals;

internal sealed class ComposingTerminalControl : TerminalControl
{
    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Left unhandled, Option+key reaches the macOS input system, which composes dead keys.
        if (!ComposesText(e))
        {
            base.OnKeyDown(e);
        }
    }

    private static bool ComposesText(KeyEventArgs e)
    {
        return e.KeyModifiers.HasFlag(KeyModifiers.Alt)
            && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == KeyModifiers.None
            && !string.IsNullOrEmpty(e.KeySymbol)
            && !char.IsControl(e.KeySymbol[0]);
    }
}
