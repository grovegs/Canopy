using System.Threading.Channels;
using GroveGames.Canopy.Configuration;
using GroveGames.Canopy.Events;

namespace GroveGames.Canopy.Tests.Events;

public sealed class EventHubTests
{
    [Fact]
    public void Publish_MultipleEvents_AssignsIncreasingSequenceAndTimestamp()
    {
        // Arrange
        var time = new TestTimeProvider();
        using var hub = CreateHub(time: time);
        var start = time.GetUtcNow();

        // Act
        hub.Publish(new AgentMessage("a"));
        time.Advance(TimeSpan.FromSeconds(1));
        hub.Publish(new AgentMessage("b"));
        using var subscription = hub.Subscribe(0);
        var envelopes = ReadAvailable(subscription.Reader);

        // Assert
        Assert.Equal(2, hub.LastSequence);
        Assert.Collection(
            envelopes,
            first =>
            {
                Assert.Equal(1, first.Sequence);
                Assert.Equal(start, first.Timestamp);
            },
            second =>
            {
                Assert.Equal(2, second.Sequence);
                Assert.Equal(start.AddSeconds(1), second.Timestamp);
            });
    }

    [Fact]
    public void Subscribe_AfterSequence_ReplaysOnlyNewerEventsThenLive()
    {
        // Arrange
        using var hub = CreateHub();
        PublishMessages(hub, 3);

        // Act
        using var subscription = hub.Subscribe(1);
        hub.Publish(new AgentMessage("live"));
        var envelopes = ReadAvailable(subscription.Reader);

        // Assert
        Assert.Equal([2L, 3L, 4L], Sequences(envelopes));
        Assert.Equal(new AgentMessage("live"), envelopes[^1].Event);
    }

    [Fact]
    public void Subscribe_AfterLatestSequence_ReceivesOnlyLiveEvents()
    {
        // Arrange
        using var hub = CreateHub();
        PublishMessages(hub, 2);

        // Act
        using var subscription = hub.Subscribe(2);
        var beforeLive = ReadAvailable(subscription.Reader);
        hub.Publish(new AgentMessage("live"));
        var afterLive = ReadAvailable(subscription.Reader);

        // Assert
        Assert.Empty(beforeLive);
        Assert.Equal([3L], Sequences(afterLive));
    }

    [Fact]
    public void Subscribe_AfterSequenceOlderThanBuffer_SendsTruncatedMarkerThenOldestBuffered()
    {
        // Arrange
        using var hub = CreateHub(capacity: 3);
        PublishMessages(hub, 5);

        // Act
        using var subscription = hub.Subscribe(0);
        var envelopes = ReadAvailable(subscription.Reader);

        // Assert
        Assert.Equal(new EventsTruncated(3), envelopes[0].Event);
        Assert.Equal(2, envelopes[0].Sequence);
        Assert.Equal([3L, 4L, 5L], Sequences(envelopes[1..]));
    }

    [Fact]
    public void Subscribe_AfterSequenceAheadOfHub_SendsTruncatedMarkerThenAllBuffered()
    {
        // Arrange: the client saw sequence 50 from a previous run of the server.
        using var hub = CreateHub();
        PublishMessages(hub, 2);

        // Act
        using var subscription = hub.Subscribe(50);
        var envelopes = ReadAvailable(subscription.Reader);

        // Assert
        Assert.Equal(new EventsTruncated(1), envelopes[0].Event);
        Assert.Equal(0, envelopes[0].Sequence);
        Assert.Equal([1L, 2L], Sequences(envelopes[1..]));
    }

    [Fact]
    public void Subscribe_EmptyHubFromStart_ReceivesNothingAndNoMarker()
    {
        // Arrange
        using var hub = CreateHub();

        // Act
        using var subscription = hub.Subscribe(0);

        // Assert
        Assert.Empty(ReadAvailable(subscription.Reader));
    }

    [Fact]
    public void Subscribe_NegativeSequence_Throws()
    {
        // Arrange
        using var hub = CreateHub();

        // Act
        var exception = Record.Exception(() => hub.Subscribe(-1));

        // Assert
        Assert.IsType<ArgumentOutOfRangeException>(exception);
    }

    [Fact]
    public async Task Publish_SlowSubscriber_DisconnectsItAndKeepsOthersFlowing()
    {
        // Arrange: each subscriber holds capacity (2) + marker (1) + backlog (1) = 4 envelopes.
        var cancellationToken = TestContext.Current.CancellationToken;
        using var hub = CreateHub(capacity: 2, subscriberBufferSize: 1);
        using var slow = hub.Subscribe(0);
        using var fast = hub.Subscribe(0);
        var fastSequences = new List<long>();

        // Act
        for (var i = 0; i < 6; i++)
        {
            hub.Publish(new AgentMessage(i.ToString()));
            fastSequences.AddRange(Sequences(ReadAvailable(fast.Reader)));
        }

        var slowEnvelopes = ReadAvailable(slow.Reader);
        await slow.Reader.Completion.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        // Assert
        Assert.True(slow.IsOverflowed);
        Assert.Equal([1L, 2L, 3L, 4L], Sequences(slowEnvelopes));
        Assert.False(fast.IsOverflowed);
        Assert.Equal([1L, 2L, 3L, 4L, 5L, 6L], fastSequences);
    }

    [Fact]
    public async Task Subscribe_WhilePublishingConcurrently_HasNoGapOrDuplicate()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        const int Total = 5000;
        using var hub = CreateHub(capacity: Total, subscriberBufferSize: Total);
        using var ready = new ManualResetEventSlim(false);
        var publisher = Task.Run(
            () =>
            {
                for (var i = 0; i < Total; i++)
                {
                    if (i == Total / 4)
                    {
                        ready.Set();
                    }

                    hub.Publish(new AgentMessage(i.ToString()));
                }
            },
            cancellationToken);

        // Act
        ready.Wait(cancellationToken);
        var after = hub.LastSequence;
        using var subscription = hub.Subscribe(after);
        await publisher;
        var sequences = Sequences(ReadAvailable(subscription.Reader));

        // Assert
        Assert.Equal(Total - after, sequences.Count);
        for (var i = 0; i < sequences.Count; i++)
        {
            Assert.Equal(after + 1 + i, sequences[i]);
        }
    }

    [Fact]
    public void Dispose_Subscription_StopsDeliveryAndCompletesReader()
    {
        // Arrange
        using var hub = CreateHub();
        var subscription = hub.Subscribe(0);

        // Act
        subscription.Dispose();
        hub.Publish(new AgentMessage("after"));

        // Assert
        Assert.Empty(ReadAvailable(subscription.Reader));
        Assert.True(subscription.Reader.Completion.IsCompleted);
        Assert.False(subscription.IsOverflowed);
    }

    [Fact]
    public void Dispose_Hub_CompletesReadersAndRejectsNewSubscribers()
    {
        // Arrange
        var hub = CreateHub();
        using var subscription = hub.Subscribe(0);

        // Act
        hub.Dispose();
        hub.Publish(new AgentMessage("dropped"));
        var exception = Record.Exception(() => hub.Subscribe(0));

        // Assert
        Assert.True(subscription.Reader.Completion.IsCompleted);
        Assert.IsType<ObjectDisposedException>(exception);
        Assert.Equal(0, hub.LastSequence);
    }

    private static EventHub CreateHub(int capacity = 10, int subscriberBufferSize = 10, TestTimeProvider? time = null)
    {
        var options = new HistoryOptions { Capacity = capacity, SubscriberBufferSize = subscriberBufferSize };
        return new EventHub(options, time ?? new TestTimeProvider());
    }

    private static void PublishMessages(EventHub hub, int count)
    {
        for (var i = 0; i < count; i++)
        {
            hub.Publish(new AgentMessage(i.ToString()));
        }
    }

    private static List<EventEnvelope> ReadAvailable(ChannelReader<EventEnvelope> reader)
    {
        var envelopes = new List<EventEnvelope>();
        while (reader.TryRead(out var envelope))
        {
            envelopes.Add(envelope);
        }

        return envelopes;
    }

    private static List<long> Sequences(List<EventEnvelope> envelopes)
    {
        var sequences = new List<long>(envelopes.Count);
        foreach (var envelope in envelopes)
        {
            sequences.Add(envelope.Sequence);
        }

        return sequences;
    }

    private sealed class TestTimeProvider : TimeProvider
    {
        private DateTimeOffset _now;

        public TestTimeProvider()
        {
            _now = new DateTimeOffset(2026, 11, 7, 10, 0, 0, TimeSpan.Zero);
        }

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta)
        {
            _now += delta;
        }
    }
}
