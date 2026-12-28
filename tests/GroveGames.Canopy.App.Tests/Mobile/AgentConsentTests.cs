using GroveGames.Canopy.App.Mobile;

namespace GroveGames.Canopy.App.Tests.Mobile;

public sealed class AgentConsentTests
{
    [Fact]
    public void Give_OneAgent_IsRememberedForThatAgentOnly()
    {
        var data = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        new AgentConsent(data).Give("Claude");

        var consent = new AgentConsent(data);

        Assert.True(consent.IsGiven("Claude"));
        Assert.False(consent.IsGiven("Codex"));
        Directory.Delete(data, recursive: true);
    }
}
