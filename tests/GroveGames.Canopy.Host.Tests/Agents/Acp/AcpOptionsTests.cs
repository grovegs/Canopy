using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Agents.Acp;

namespace GroveGames.Canopy.Host.Tests.Agents.Acp;

public sealed class AcpOptionsTests
{
    [Fact]
    public void AddStartMode_AgentTakesTheModeWhenItStarts_OffersItsModes()
    {
        var options = AcpOptions.AddStartMode([new AgentOption("model", "Model", "a", [new AgentChoice("a", "A", string.Empty)])], AcpAgentInfo.Grok);

        Assert.Equal(["model", "mode"], options.Select(static option => option.Id));
        Assert.Equal(["Your settings", "Ask first", "Accept edits", "Auto"], options[1].Choices.Select(static choice => choice.Name));
        Assert.Equal(options[1].Choices[0].Value, options[1].Value);
    }

    [Fact]
    public void AddStartMode_AgentListsItsModes_AddsNothing()
    {
        Assert.Empty(AcpOptions.AddStartMode([], AcpAgentInfo.Codex));
    }

    [Theory]
    [InlineData("acceptEdits", "--permission-mode acceptEdits agent stdio")]
    [InlineData("auto", "--permission-mode auto agent stdio")]
    [InlineData("", "agent stdio")]
    [InlineData("bypassPermissions", "agent stdio")]
    public void GetStartArguments_Mode_IsGivenOnlyWhenItIsOffered(string mode, string expected)
    {
        Assert.Equal(expected, string.Join(' ', AcpOptions.GetStartArguments(AcpAgentInfo.Grok, [new AgentSetting("mode", mode)])));
    }

    [Fact]
    public void GetStartArguments_AgentListsItsModes_GivesNone()
    {
        Assert.Equal(AcpAgentInfo.Codex.Arguments, AcpOptions.GetStartArguments(AcpAgentInfo.Codex, [new AgentSetting("mode", "agent")]));
    }
}
