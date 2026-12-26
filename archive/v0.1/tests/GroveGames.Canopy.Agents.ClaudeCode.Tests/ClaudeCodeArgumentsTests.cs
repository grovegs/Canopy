using GroveGames.Canopy.Agents.ClaudeCode;

namespace GroveGames.Canopy.Agents.ClaudeCode.Tests;

public sealed class ClaudeCodeArgumentsTests
{
    [Fact]
    public void Build_Defaults_UsesStreamJsonWithSafePermissions()
    {
        // Act
        var arguments = ClaudeCodeArguments.Build(new ClaudeCodeAgentOptions(), null, null);

        // Assert
        Assert.Equal(
            ["-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose",
             "--permission-mode", "acceptEdits", "--permission-prompts", "none"],
            arguments);
    }

    [Fact]
    public void Build_ResumeInstructionsAndModel_AddsEachAsSeparateArguments()
    {
        // Arrange
        var options = new ClaudeCodeAgentOptions { Model = "sonnet" };
        const string Instructions = "Drive the Editor with the unity CLI.\nAlways pass --project-path.";

        // Act
        var arguments = ClaudeCodeArguments.Build(options, "session-1", Instructions);

        // Assert
        Assert.Equal(
            ["--model", "sonnet", "--resume", "session-1", "--append-system-prompt", Instructions],
            arguments[10..]);
    }

    [Fact]
    public void Build_AllowedToolsAndExtraArguments_PutsVariadicToolsLast()
    {
        // Arrange
        var options = new ClaudeCodeAgentOptions
        {
            AllowedTools = ["Bash(unity:*)", "Bash(git diff:*)"],
            ExtraArguments = ["--effort", "high"],
        };

        // Act
        var arguments = ClaudeCodeArguments.Build(options, null, null);

        // Assert
        Assert.Equal(["--effort", "high", "--allowedTools", "Bash(unity:*)", "Bash(git diff:*)"], arguments[10..]);
    }

    [Fact]
    public void Build_BlankOptionalValues_AreLeftOut()
    {
        // Arrange
        var options = new ClaudeCodeAgentOptions { Model = " " };

        // Act
        var arguments = ClaudeCodeArguments.Build(options, "", "  ");

        // Assert
        Assert.Equal(10, arguments.Length);
    }
}
