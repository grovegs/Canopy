namespace GroveGames.Canopy.Engines;

/// <summary>Creates engines of one kind. Registered in DI, one per engine kind.</summary>
public interface IEngineProvider
{
    /// <summary>Kebab-case id used in configuration, for example <c>unity</c>.</summary>
    string Id { get; }

    /// <summary>Human-readable name shown on the phone.</summary>
    string DisplayName { get; }

    /// <summary>Creates an engine for one session.</summary>
    IEngine Create(EngineContext context);
}
