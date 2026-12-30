using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Agents.Claude;

namespace GroveGames.Canopy.Host.Tests.Agents.Claude;

public sealed class ClaudeUsageTests
{
    private static string Answer(string limits)
    {
        return """
            {"type":"system","subtype":"status"}
            {"type":"control_response","response":{"subtype":"success","request_id":"usage","response":{"subscription_type":"max","rate_limits_available":true,"rate_limits":LIMITS,"behaviors":null}}}
            """.Replace("LIMITS", limits, StringComparison.Ordinal);
    }

    [Fact]
    public void TryRead_Subscription_HasItsWindows()
    {
        var output = Answer("""{"five_hour":{"utilization":38,"resets_at":"2026-12-30T19:00:00.000000+00:00"},"seven_day":{"utilization":19.4,"resets_at":null},"seven_day_opus":null,"seven_day_sonnet":{"utilization":4,"resets_at":"2027-01-02T09:00:00+00:00"},"seven_day_oauth_apps":null}""");

        Assert.True(ClaudeUsage.TryRead(output, out var meters));

        Assert.Equal(
            [
                new AgentMeter("5 hours", string.Empty, 38, new DateTimeOffset(2026, 12, 30, 19, 0, 0, TimeSpan.Zero)),
                new AgentMeter("Week", string.Empty, 19.4, null),
                new AgentMeter("Week", "Sonnet", 4, new DateTimeOffset(2027, 1, 2, 9, 0, 0, TimeSpan.Zero)),
            ],
            meters);
    }

    [Fact]
    public void TryRead_ModelsHaveTheirNames_UsesThose()
    {
        var output = Answer("""{"five_hour":null,"seven_day":{"utilization":10,"resets_at":null},"seven_day_opus":{"utilization":50,"resets_at":null},"model_scoped":[{"display_name":"Opus 5.6","utilization":50,"resets_at":null},{"display_name":"Fable","utilization":null,"resets_at":null}]}""");

        Assert.True(ClaudeUsage.TryRead(output, out var meters));

        Assert.Equal([new AgentMeter("Week", string.Empty, 10, null), new AgentMeter("Week", "Opus 5.6", 50, null)], meters);
    }

    [Fact]
    public void TryRead_RecordedAnswerWithoutLimits_HasNothingToShow()
    {
        var output = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Agents", "Claude", "Recordings", "usage-without-limits.jsonl"));

        Assert.True(ClaudeUsage.TryRead(output, out var meters));

        Assert.Empty(meters);
    }

    [Fact]
    public void TryRead_LimitsCouldNotBeRead_KeepsWhatWasKnown()
    {
        var output = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Agents", "Claude", "Recordings", "usage-not-answered.jsonl"));

        Assert.False(ClaudeUsage.TryRead(output, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"type":"control_response","response":{"subtype":"error","request_id":"usage","error":"Unsupported control request subtype: get_usage"}}""")]
    public void TryRead_NoAnswer_IsFalse(string output)
    {
        Assert.False(ClaudeUsage.TryRead(output, out _));
    }
}
