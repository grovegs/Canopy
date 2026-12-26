using Avalonia.Input;
using SvcSystems.UI.Terminal;

namespace TerminalSpike;

/// <summary>
/// The base control sends Option+key from KeyDown and marks it handled, so macOS never sees dead keys.
/// Here a key that only composes text is left unhandled and arrives through text input instead.
/// </summary>
internal sealed class ComposingTerminalControl : TerminalControl
{
    protected override void OnKeyDown(KeyEventArgs e)
    {
        var composes = Model is { OptionAsMetaKey: false }
            && e.KeyModifiers.HasFlag(KeyModifiers.Alt)
            && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0
            && e.KeySymbol is { Length: > 0 } symbol
            && !char.IsControl(symbol[0]);
        if (!composes)
        {
            base.OnKeyDown(e);
        }
    }
}
