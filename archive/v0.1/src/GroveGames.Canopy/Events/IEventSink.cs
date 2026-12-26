namespace GroveGames.Canopy.Events;

/// <summary>Receives every event agents, engines and the session produce.</summary>
public interface IEventSink
{
    /// <summary>Publishes an event. Never blocks on slow consumers.</summary>
    void Publish(CanopyEvent canopyEvent);
}
