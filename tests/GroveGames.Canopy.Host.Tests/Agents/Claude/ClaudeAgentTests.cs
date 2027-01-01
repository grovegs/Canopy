using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Agents.Claude;

namespace GroveGames.Canopy.Host.Tests.Agents.Claude;

public sealed class ClaudeAgentTests
{
    [Theory]
    [InlineData("""{"loggedIn":true,"authMethod":"claude.ai"}""", AgentStatus.Ready)]
    [InlineData("""{"loggedIn":false,"authMethod":"none"}""", AgentStatus.SignedOut)]
    [InlineData("Error: claude native binary not installed.", AgentStatus.NotInstalled)]
    [InlineData("", AgentStatus.NotInstalled)]
    public void ReadStatus_CliOutput_IsUnderstood(string output, AgentStatus expected)
    {
        Assert.Equal(expected, ClaudeAgent.ReadStatus(output));
    }

    [Fact]
    public async Task GetStatusAsync_MissingCommand_IsNotInstalled()
    {
        var status = await new ClaudeAgent("/nonexistent/claude", TimeProvider.System).GetStatusAsync("/game", TestContext.Current.CancellationToken);

        Assert.Equal(AgentStatus.NotInstalled, status);
    }
}
