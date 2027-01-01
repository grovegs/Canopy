using Avalonia;
using Avalonia.Controls;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Chats;

internal sealed class LateMessage : Decorator
{
    private const double LetterWidth = 7.5;
    private const double LineHeight = 21;

    private readonly Func<ChatMessage, Control> _create;
    private readonly ChatMessage _message;
    private readonly int _lines;

    public LateMessage(ChatMessage message, Func<ChatMessage, Control> create)
    {
        ArgumentNullException.ThrowIfNull(create);

        _message = message;
        _create = create;
        _lines = message.Text.AsSpan().Count('\n') + 1;
    }

    public void Load()
    {
        Child ??= _create(_message);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Child is not null)
        {
            return base.MeasureOverride(availableSize);
        }

        var wrapped = _message.Text.Length * LetterWidth / Math.Max(1, availableSize.Width);
        return new Size(0, Math.Ceiling(Math.Max(_lines, wrapped)) * LineHeight);
    }
}
