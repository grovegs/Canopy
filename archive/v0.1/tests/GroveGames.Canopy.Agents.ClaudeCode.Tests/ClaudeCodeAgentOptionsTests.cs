using GroveGames.Canopy.Agents.ClaudeCode;

namespace GroveGames.Canopy.Agents.ClaudeCode.Tests;

public sealed class ClaudeCodeAgentOptionsTests
{
    [Fact]
    public void Validate_Defaults_Succeeds()
    {
        // Arrange
        var validator = new ClaudeCodeAgentOptionsValidator();

        // Act
        var result = validator.Validate(null, new ClaudeCodeAgentOptions());

        // Assert
        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("default", "none")]
    [InlineData("acceptEdits", "ask")]
    public void Validate_UnknownPermissionValue_Fails(string permissionMode, string permissionPrompts)
    {
        // Arrange
        var validator = new ClaudeCodeAgentOptionsValidator();
        var options = new ClaudeCodeAgentOptions { PermissionMode = permissionMode, PermissionPrompts = permissionPrompts };

        // Act
        var result = validator.Validate(null, options);

        // Assert
        Assert.True(result.Failed);
    }

    [Fact]
    public void Validate_InterruptTimeoutOutOfRange_Fails()
    {
        // Arrange
        var validator = new ClaudeCodeAgentOptionsValidator();

        // Act
        var result = validator.Validate(null, new ClaudeCodeAgentOptions { InterruptTimeoutSeconds = 0 });

        // Assert
        Assert.True(result.Failed);
    }

    [Fact]
    public void SkipsPermissionChecks_Defaults_IsFalse()
    {
        // Act
        var skips = new ClaudeCodeAgentOptions().SkipsPermissionChecks();

        // Assert
        Assert.False(skips);
    }

    [Theory]
    [InlineData("bypassPermissions", new string[0])]
    [InlineData("acceptEdits", new[] { "--dangerously-skip-permissions" })]
    [InlineData("acceptEdits", new[] { "--allow-dangerously-skip-permissions" })]
    [InlineData("acceptEdits", new[] { "--permission-mode", "bypassPermissions" })]
    public void SkipsPermissionChecks_DangerousSetting_IsTrue(string permissionMode, string[] extraArguments)
    {
        // Arrange
        var options = new ClaudeCodeAgentOptions
        {
            PermissionMode = permissionMode,
            ExtraArguments = new List<string>(extraArguments),
        };

        // Act
        var skips = options.SkipsPermissionChecks();

        // Assert
        Assert.True(skips);
    }
}
