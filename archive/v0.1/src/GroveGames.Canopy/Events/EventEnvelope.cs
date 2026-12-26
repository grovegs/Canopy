namespace GroveGames.Canopy.Events;

/// <summary>An event with its position in the stream and when it happened.</summary>
public sealed record EventEnvelope(long Sequence, DateTimeOffset Timestamp, CanopyEvent Event);
