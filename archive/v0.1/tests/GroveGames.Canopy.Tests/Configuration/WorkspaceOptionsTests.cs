using GroveGames.Canopy.Configuration;

namespace GroveGames.Canopy.Tests.Configuration;

public sealed class WorkspaceOptionsTests
{
    [Fact]
    public void Validate_ProjectPathSet_Succeeds()
    {
        // Arrange
        var validator = new WorkspaceOptionsValidator();

        // Act
        var result = validator.Validate(null, new WorkspaceOptions { ProjectPath = "/projects/game" });

        // Assert
        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_MissingProjectPath_Fails()
    {
        // Arrange
        var validator = new WorkspaceOptionsValidator();

        // Act
        var result = validator.Validate(null, new WorkspaceOptions());

        // Assert
        Assert.True(result.Failed);
        Assert.Contains(nameof(WorkspaceOptions.ProjectPath), result.FailureMessage);
    }
}
