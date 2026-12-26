using GroveGames.Canopy.Configuration;

namespace GroveGames.Canopy.Tests.Configuration;

public sealed class CanopyOptionsTests
{
    [Fact]
    public void Validate_AgentAndEngineSet_Succeeds()
    {
        // Arrange
        var validator = new CanopyOptionsValidator();

        // Act
        var result = validator.Validate(null, new CanopyOptions { Agent = "claude-code", Engine = "unity" });

        // Assert
        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("", "unity", "Agent")]
    [InlineData("claude-code", "", "Engine")]
    public void Validate_MissingProvider_FailsNamingTheField(string agent, string engine, string field)
    {
        // Arrange
        var validator = new CanopyOptionsValidator();

        // Act
        var result = validator.Validate(null, new CanopyOptions { Agent = agent, Engine = engine });

        // Assert
        Assert.True(result.Failed);
        Assert.Contains(field, result.FailureMessage);
    }
}
