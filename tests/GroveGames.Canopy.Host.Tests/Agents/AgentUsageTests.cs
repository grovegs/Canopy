using GroveGames.Canopy.Host.Agents;

namespace GroveGames.Canopy.Host.Tests.Agents;

public sealed class AgentUsageTests
{
    [Fact]
    public void Set_SameAgain_TellsNobody()
    {
        var usage = new AgentUsage();
        var changes = 0;
        usage.Changed += () => changes++;

        usage.Set([new AgentMeter("Week", string.Empty, 10, null)]);
        usage.Set([new AgentMeter("Week", string.Empty, 10, null)]);
        usage.Set([]);

        Assert.Equal(2, changes);
        Assert.Empty(usage.Meters);
    }

    [Fact]
    public void GetLeft_WindowHasEnded_IsFullAgain()
    {
        var reset = new DateTimeOffset(2026, 12, 30, 19, 0, 0, TimeSpan.Zero);
        var meter = new AgentMeter("5 hours", string.Empty, 90.4, reset);

        Assert.Equal((10, 100), (meter.GetLeft(reset.AddSeconds(-1)), meter.GetLeft(reset)));
        Assert.Equal(0, new AgentMeter("Week", string.Empty, 130, null).GetLeft(reset));
    }
}
