using GroveGames.Canopy.Configuration;

namespace GroveGames.Canopy.Tests.Configuration;

public sealed class HistoryOptionsTests
{
    [Fact]
    public void Validate_Defaults_Succeeds()
    {
        // Arrange
        var validator = new HistoryOptionsValidator();

        // Act
        var result = validator.Validate(null, new HistoryOptions());

        // Assert
        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData(0, 16384, 256)]
    [InlineData(1000, 100, 256)]
    [InlineData(1000, 16384, 0)]
    public void Validate_OutOfRange_Fails(int capacity, int maxEventBytes, int subscriberBufferSize)
    {
        // Arrange
        var validator = new HistoryOptionsValidator();
        var options = new HistoryOptions
        {
            Capacity = capacity,
            MaxEventBytes = maxEventBytes,
            SubscriberBufferSize = subscriberBufferSize,
        };

        // Act
        var result = validator.Validate(null, options);

        // Assert
        Assert.True(result.Failed);
    }
}
