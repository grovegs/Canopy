using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Engines;

// How opening or closing went. An engine that would show a dialog returns a question instead, and the user answers it in the tab.
public readonly struct EngineResult
{
    private readonly EngineStatus _status;
    private readonly string _text;
    private readonly string _details;
    private readonly ImmutableArray<EngineChoice> _choices;

    public EngineStatus Status => _status;
    public string Text => _text ?? string.Empty;
    public string Details => _details ?? string.Empty;

    // The first one is the recommended one.
    public ImmutableArray<EngineChoice> Choices => _choices.IsDefault ? [] : _choices;

    private EngineResult(EngineStatus status, string text, string details, ImmutableArray<EngineChoice> choices)
    {
        _status = status;
        _text = text;
        _details = details;
        _choices = choices;
    }

    public static EngineResult Open()
    {
        return new EngineResult(EngineStatus.Open, string.Empty, string.Empty, []);
    }

    public static EngineResult Closed()
    {
        return new EngineResult(EngineStatus.Closed, string.Empty, string.Empty, []);
    }

    public static EngineResult Failed(string details)
    {
        ArgumentNullException.ThrowIfNull(details);

        return new EngineResult(EngineStatus.Failed, string.Empty, details, []);
    }

    public static EngineResult Question(string text, string details, ImmutableArray<EngineChoice> choices)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        ArgumentNullException.ThrowIfNull(details);
        ArgumentOutOfRangeException.ThrowIfZero(choices.Length);

        return new EngineResult(EngineStatus.Question, text, details, choices);
    }
}
