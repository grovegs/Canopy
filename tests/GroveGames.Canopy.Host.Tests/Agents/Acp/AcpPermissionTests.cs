using System.Text.Json;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Agents.Acp;

namespace GroveGames.Canopy.Host.Tests.Agents.Acp;

public sealed class AcpPermissionTests
{
    private static AcpPermission Read(params string[] kinds)
    {
        using var document = JsonDocument.Parse($"{{\"options\":[{string.Join(',', kinds.Select(static kind => $"{{\"optionId\":\"id-{kind}\",\"kind\":\"{kind}\"}}"))}]}}");
        return AcpPermission.Read(document.RootElement);
    }

    [Fact]
    public void Choose_AllKinds_TakesTheOneForTheAnswer()
    {
        var permission = Read("allow_always", "allow_once", "reject_always", "reject_once");

        Assert.Equal("id-allow_once", permission.Choose(AgentPermissionAnswer.Allow));
        Assert.Equal("id-allow_always", permission.Choose(AgentPermissionAnswer.AlwaysAllow));
        Assert.Equal("id-reject_once", permission.Choose(AgentPermissionAnswer.Deny));
    }

    [Fact]
    public void Choose_OnlyAlwaysIsOffered_NeverAllowsMoreThanAsked()
    {
        var permission = Read("allow_always");

        Assert.Null(permission.Choose(AgentPermissionAnswer.Allow));
        Assert.Null(permission.Choose(AgentPermissionAnswer.Deny));
    }
}
