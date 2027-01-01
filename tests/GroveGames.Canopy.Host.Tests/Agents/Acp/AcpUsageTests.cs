using System.Text.Json;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Agents.Acp;

namespace GroveGames.Canopy.Host.Tests.Agents.Acp;

public sealed class AcpUsageTests
{
    private static AgentMeter[] Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        return [.. AcpUsage.Read(document.RootElement)];
    }

    [Fact]
    public void Read_CodexPools_HasEveryWindowWithAShare()
    {
        var meters = Read("""
            {"pools":[
              {"poolId":"codex","state":"available","meters":[
                {"meterId":"primary","usedPercent":38,"window":"PT5H","label":"5h limit","resetsAt":"2026-12-30T19:00:00.000Z"},
                {"meterId":"secondary","usedPercent":19,"window":"P7D","label":"Weekly limit"}]},
              {"poolId":"codex_small","label":"Small model","meters":[{"meterId":"primary","usedPercent":100,"window":"P7D","label":"Weekly limit","status":"exceeded"}]},
              {"poolId":"credits","label":"Credits","meters":[
                {"meterId":"balance","unit":"credits","remaining":12},
                {"meterId":"spend_cap","label":"Monthly spend limit","window":"P1M","unit":"USD","used":5,"limit":20}]}]}
            """);

        Assert.Equal(
            [
                new AgentMeter("5 hours", string.Empty, 38, new DateTimeOffset(2026, 12, 30, 19, 0, 0, TimeSpan.Zero)),
                new AgentMeter("Week", string.Empty, 19, null),
                new AgentMeter("Week", "Small model", 100, null),
                new AgentMeter("Month", "Credits", 25, null),
            ],
            meters);
    }

    [Theory]
    [InlineData("PT1H", "Hour")]
    [InlineData("PT90M", "90 minutes")]
    [InlineData("P1D", "Day")]
    [InlineData("P30D", "30 days")]
    [InlineData("soon", "Limit of the maker")]
    [InlineData("", "Limit of the maker")]
    public void Read_Window_HasAName(string window, string expected)
    {
        var meter = Assert.Single(Read($$"""{"pools":[{"poolId":"a","meters":[{"meterId":"m","usedPercent":1,"window":"{{window}}","label":"Limit of the maker"}]}]}"""));

        Assert.Equal(expected, meter.Name);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"pools":null}""")]
    [InlineData("""{"pools":[{"poolId":"codex","meters":[]}]}""")]
    [InlineData("""{"pools":[{"poolId":"codex","meters":[{"meterId":"m","used":1,"limit":0}]}]}""")]
    public void Read_NothingKnown_IsEmpty(string json)
    {
        Assert.Empty(Read(json));
    }
}
