using System.Threading.Channels;

namespace GroveGames.Canopy.Events;

/// <summary>Numbers every event, keeps a bounded replay buffer, and fans events out to subscribers.</summary>
public interface IEventHub : IEventSink
{
    /// <summary>Sequence of the most recent event, or 0 when nothing was published.</summary>
    long LastSequence { get; }

    /// <summary>
    /// Subscribes to events with a sequence greater than <paramref name="afterSequence"/>: buffered
    /// events first, then live ones, with no gap or duplicate between them. If that position is no
    /// longer available, the first envelope carries <see cref="EventsTruncated"/>.
    /// </summary>
    IEventSubscription Subscribe(long afterSequence);
}

/// <summary>One subscriber's view of the event stream. Dispose to unsubscribe.</summary>
public interface IEventSubscription : IDisposable
{
    /// <summary>Envelopes in sequence order. Completes when the subscription ends.</summary>
    ChannelReader<EventEnvelope> Reader { get; }

    /// <summary>
    /// True when the subscriber fell too far behind and was disconnected. It should reconnect with
    /// its last sequence and replay.
    /// </summary>
    bool IsOverflowed { get; }
}
