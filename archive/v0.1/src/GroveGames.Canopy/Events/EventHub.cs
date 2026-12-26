using System.Threading.Channels;
using GroveGames.Canopy.Configuration;

namespace GroveGames.Canopy.Events;

/// <summary>
/// Thread-safe <see cref="IEventHub"/>. Publishing never blocks: a subscriber whose channel is full is
/// disconnected and must reconnect and replay.
/// </summary>
public sealed class EventHub : IEventHub, IDisposable
{
    private readonly Lock _lock;
    private readonly EventEnvelope[] _buffer;
    private readonly List<Subscription> _subscriptions;
    private readonly TimeProvider _timeProvider;
    private readonly int _subscriberCapacity;
    private int _head;
    private int _count;
    private long _lastSequence;
    private volatile int _disposed;

    /// <summary>Creates a hub.</summary>
    public EventHub(HistoryOptions options, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Capacity, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.SubscriberBufferSize, 1);

        _lock = new Lock();
        _buffer = new EventEnvelope[options.Capacity];
        _subscriptions = new List<Subscription>();
        _timeProvider = timeProvider;

        // Room for a full replay (plus the truncation marker) and the live backlog on top of it.
        _subscriberCapacity = options.Capacity + 1 + options.SubscriberBufferSize;
    }

    /// <inheritdoc />
    public long LastSequence
    {
        get
        {
            lock (_lock)
            {
                return _lastSequence;
            }
        }
    }

    /// <inheritdoc />
    /// <remarks>Events published after the hub is disposed are dropped.</remarks>
    public void Publish(CanopyEvent canopyEvent)
    {
        ArgumentNullException.ThrowIfNull(canopyEvent);

        lock (_lock)
        {
            if (_disposed != 0)
            {
                return;
            }

            var envelope = new EventEnvelope(++_lastSequence, _timeProvider.GetUtcNow(), canopyEvent);
            Append(envelope);

            for (var i = _subscriptions.Count - 1; i >= 0; i--)
            {
                var subscription = _subscriptions[i];
                if (!subscription.Writer.TryWrite(envelope))
                {
                    _subscriptions.RemoveAt(i);
                    subscription.Overflow();
                }
            }
        }
    }

    /// <inheritdoc />
    public IEventSubscription Subscribe(long afterSequence)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(afterSequence);

        var channel = Channel.CreateBounded<EventEnvelope>(new BoundedChannelOptions(_subscriberCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
        });
        var subscription = new Subscription(this, channel);

        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            Replay(afterSequence, channel.Writer);
            _subscriptions.Add(subscription);
        }

        return subscription;
    }

    /// <summary>Completes every subscription. Later publishes are dropped.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            for (var i = 0; i < _subscriptions.Count; i++)
            {
                _subscriptions[i].Writer.TryComplete();
            }

            _subscriptions.Clear();
        }
    }

    private void Append(EventEnvelope envelope)
    {
        if (_count < _buffer.Length)
        {
            _buffer[(_head + _count) % _buffer.Length] = envelope;
            _count++;
            return;
        }

        _buffer[_head] = envelope;
        _head = (_head + 1) % _buffer.Length;
    }

    private void Replay(long afterSequence, ChannelWriter<EventEnvelope> writer)
    {
        var oldestSequence = _lastSequence - _count + 1;
        var startSequence = afterSequence + 1;

        // Too old for the buffer, or ahead of the hub (the client saw a previous run of the server).
        if (afterSequence < oldestSequence - 1 || afterSequence > _lastSequence)
        {
            var marker = new EventsTruncated(oldestSequence);
            writer.TryWrite(new EventEnvelope(oldestSequence - 1, _timeProvider.GetUtcNow(), marker));
            startSequence = oldestSequence;
        }

        for (var sequence = startSequence; sequence <= _lastSequence; sequence++)
        {
            var offset = (int)(sequence - oldestSequence);
            writer.TryWrite(_buffer[(_head + offset) % _buffer.Length]);
        }
    }

    private void Remove(Subscription subscription)
    {
        lock (_lock)
        {
            _subscriptions.Remove(subscription);
        }
    }

    private sealed class Subscription : IEventSubscription
    {
        private readonly EventHub _hub;
        private readonly Channel<EventEnvelope> _channel;
        private volatile bool _isOverflowed;
        private volatile int _disposed;

        public Subscription(EventHub hub, Channel<EventEnvelope> channel)
        {
            _hub = hub;
            _channel = channel;
        }

        public ChannelReader<EventEnvelope> Reader => _channel.Reader;

        public bool IsOverflowed => _isOverflowed;

        public ChannelWriter<EventEnvelope> Writer => _channel.Writer;

        public void Overflow()
        {
            _isOverflowed = true;
            _channel.Writer.TryComplete();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _hub.Remove(this);
            _channel.Writer.TryComplete();
        }
    }
}
