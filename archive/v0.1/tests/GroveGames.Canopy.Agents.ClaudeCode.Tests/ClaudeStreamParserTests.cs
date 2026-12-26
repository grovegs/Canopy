using System.Text;
using System.Text.Json;
using GroveGames.Canopy.Agents.ClaudeCode;
using GroveGames.Canopy.Events;
using Microsoft.Extensions.Logging;

namespace GroveGames.Canopy.Agents.ClaudeCode.Tests;

public sealed class ClaudeStreamParserTests
{
    private const string ProjectPath = "/projects/sample-game";
    private const string SessionId = "e65373a8-f094-4ba6-a1c2-900b83dc9fe4";

    [Fact]
    public void Parse_ToolUseFixture_MapsBothTurns()
    {
        // Arrange
        var parser = CreateParser();

        // Act
        var events = ParseFixture(parser, "tool-use-and-denied-edit.jsonl");

        // Assert
        Assert.Collection(
            events,
            e => Assert.Equal(new AgentSessionStarted(SessionId, "claude-sonnet-5-5"), e),
            e =>
            {
                var started = Assert.IsType<AgentToolStarted>(e);
                Assert.Equal("toolu_01PVNQ6vvZNPXeP7HNECCS8G", started.CallId);
                Assert.Equal("Read", started.Tool);
                Assert.Equal("Assets/Scripts/Player/JumpConfig.cs", started.Summary);
                Assert.Equal(ProjectPath + "/Assets/Scripts/Player/JumpConfig.cs", started.Input.GetProperty("file_path").GetString());
            },
            e => Assert.Equal(new LogEmitted(LogLevel.Warning, "claude-code", "Claude usage is at 89% of the weekly limit."), e),
            e =>
            {
                var completed = Assert.IsType<AgentToolCompleted>(e);
                Assert.Equal("toolu_01PVNQ6vvZNPXeP7HNECCS8G", completed.CallId);
                Assert.False(completed.IsError);
                Assert.Contains("public float JumpHeight = 2.5f;", completed.Output);
            },
            e => Assert.Equal(new AgentMessage("The jump height in `JumpConfig.cs` is `2.5f` (with gravity set to `-19.6f`)."), e),
            e => Assert.Equal(new AgentTurnCompleted(false, 6919, 2, 0.16417199999999998m), e),
            e =>
            {
                var started = Assert.IsType<AgentToolStarted>(e);
                Assert.Equal("Edit", started.Tool);
                Assert.Equal("Assets/Scripts/Player/JumpConfig.cs", started.Summary);
            },
            e =>
            {
                var log = Assert.IsType<LogEmitted>(e);
                Assert.Equal(LogLevel.Warning, log.Level);
                Assert.StartsWith("Claude Code wasn't allowed to use Edit", log.Text);
            },
            e =>
            {
                var completed = Assert.IsType<AgentToolCompleted>(e);
                Assert.Equal("toolu_01AMxscfDJo8wtcRNXYYnXXt", completed.CallId);
                Assert.True(completed.IsError);
            },
            e => Assert.StartsWith("I couldn't make the edit", Assert.IsType<AgentMessage>(e).Text),
            e => Assert.Equal(new AgentTurnCompleted(false, 6707, 2, 0.1778271m - 0.16417199999999998m), e));
    }

    [Fact]
    public void Parse_InterruptFixture_EndsTurnWithError()
    {
        // Arrange
        var parser = CreateParser();

        // Act
        var events = ParseFixture(parser, "interrupt.jsonl");

        // Assert
        Assert.Collection(
            events,
            e => Assert.Equal("214754fb-b137-462a-8234-e709344b4557", Assert.IsType<AgentSessionStarted>(e).SessionId),
            e => Assert.Equal("Read", Assert.IsType<AgentToolStarted>(e).Tool),
            e => Assert.IsType<LogEmitted>(e),
            e => Assert.True(Assert.IsType<AgentToolCompleted>(e).IsError),
            e => Assert.Equal(new AgentTurnCompleted(true, 2985, 3, 0.158216m), e));
    }

    [Fact]
    public void Parse_ResumeFixtureFromEarlierRun_ReportsFirstTurnCostAsUnknown()
    {
        // Arrange
        var parser = CreateParser(resumingSession: true);

        // Act
        var events = ParseFixture(parser, "resume.jsonl");

        // Assert
        Assert.Collection(
            events,
            e => Assert.Equal(new AgentSessionStarted(SessionId, "claude-sonnet-5-5"), e),
            e => Assert.Equal("The jump height I found was `2.5f`, set as `JumpHeight` in `JumpConfig.cs`.", Assert.IsType<AgentMessage>(e).Text),
            e => Assert.IsType<LogEmitted>(e),
            e => Assert.Equal(new AgentTurnCompleted(false, 4190, 1, null), e));
    }

    [Fact]
    public void Parse_ResumeAfterEarlierTurnsInSameParser_ContinuesCumulativeCost()
    {
        // Arrange: the same agent saw the first process, then restarted with --resume.
        var parser = CreateParser();
        _ = ParseFixture(parser, "tool-use-and-denied-edit.jsonl");

        // Act
        var events = ParseFixture(parser, "resume.jsonl");

        // Assert: same session (no new AgentSessionStarted), cost is the difference, warning not repeated.
        Assert.Collection(
            events,
            e => Assert.IsType<AgentMessage>(e),
            e => Assert.Equal(new AgentTurnCompleted(false, 4190, 1, 0.2133341m - 0.1778271m), e));
    }

    [Fact]
    public void Parse_NotJson_ReturnsMalformedWithoutEvents()
    {
        // Arrange
        var parser = CreateParser();
        var output = new List<CanopyEvent>();

        // Act
        var outcome = parser.Parse("Warning: something went wrong"u8, output);

        // Assert
        Assert.Equal(ParseOutcome.Malformed, outcome);
        Assert.Empty(output);
    }

    [Theory]
    [InlineData("""{"type":"control_response","response":{"subtype":"success"}}""")]
    [InlineData("""{"type":"system","subtype":"task_summary","detail":"Reading"}""")]
    [InlineData("""{"type":"stream_event","event":{}}""")]
    [InlineData("""{"type":"user","message":{"role":"user","content":[{"type":"text","text":"[Request interrupted by user]"}]}}""")]
    public void Parse_UnusedEventType_ReturnsIgnoredWithoutEvents(string line)
    {
        // Arrange
        var parser = CreateParser();
        var output = new List<CanopyEvent>();

        // Act
        var outcome = parser.Parse(Encoding.UTF8.GetBytes(line), output);

        // Assert
        Assert.Equal(ParseOutcome.Ignored, outcome);
        Assert.Empty(output);
    }

    [Fact]
    public void Parse_ToolResultWithBlocks_JoinsTextAndMarksImages()
    {
        // Arrange
        var parser = CreateParser();
        const string Line = """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"t1","content":[{"type":"text","text":"first"},{"type":"image","source":{}},{"type":"text","text":"last"}]}]}}""";

        // Act
        var events = Parse(parser, Line);

        // Assert
        Assert.Equal(new AgentToolCompleted("t1", false, "first\n[image]\nlast"), Assert.Single(events));
    }

    [Fact]
    public void Parse_LargeToolOutput_TruncatesWithMarker()
    {
        // Arrange
        var parser = CreateParser(maxEventBytes: 1024);
        var line = $$$"""{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"t1","content":"{{{new string('a', 5000)}}}"}]}}""";

        // Act
        var completed = Assert.IsType<AgentToolCompleted>(Assert.Single(Parse(parser, line)));

        // Assert
        Assert.True(Encoding.UTF8.GetByteCount(completed.Output) <= 1024);
        Assert.EndsWith("more bytes]", completed.Output);
    }

    [Fact]
    public void Parse_LargeToolInput_OmitsInputButKeepsSummary()
    {
        // Arrange
        var parser = CreateParser(maxEventBytes: 1024);
        var line = $$$"""{"type":"assistant","message":{"content":[{"type":"tool_use","id":"t1","name":"Write","input":{"file_path":"/projects/sample-game/a.txt","content":"{{{new string('b', 5000)}}}"}}]}}""";

        // Act
        var started = Assert.IsType<AgentToolStarted>(Assert.Single(Parse(parser, line)));

        // Assert
        Assert.Equal("a.txt", started.Summary);
        Assert.True(started.Input.GetProperty("omitted").GetBoolean());
    }

    [Theory]
    [InlineData("""{"command":"unity recompile --project-path .\nsecond line","description":"Recompile"}""", "unity recompile --project-path .")]
    [InlineData("""{"file_path":"/elsewhere/Notes.md"}""", "/elsewhere/Notes.md")]
    [InlineData("""{"pattern":"JumpHeight","path":"/projects/sample-game/Assets"}""", "Assets")]
    [InlineData("""{"url":"https://docs.unity3d.com"}""", "https://docs.unity3d.com")]
    [InlineData("""{"unknown":1}""", "")]
    public void Parse_ToolUse_SummarizesMostUsefulInput(string input, string summary)
    {
        // Arrange
        var parser = CreateParser();
        var line = $$$"""{"type":"assistant","message":{"content":[{"type":"tool_use","id":"t1","name":"Bash","input":{{{input}}}}]}}""";

        // Act
        var started = Assert.IsType<AgentToolStarted>(Assert.Single(Parse(parser, line)));

        // Assert
        Assert.Equal(summary, started.Summary);
    }

    [Fact]
    public void Parse_LongSummary_IsCutWithEllipsis()
    {
        // Arrange
        var parser = CreateParser();
        var line = $$$"""{"type":"assistant","message":{"content":[{"type":"tool_use","id":"t1","name":"Bash","input":{"command":"{{{new string('x', 300)}}}"}}]}}""";

        // Act
        var started = Assert.IsType<AgentToolStarted>(Assert.Single(Parse(parser, line)));

        // Assert
        Assert.Equal(120, started.Summary.Length);
        Assert.EndsWith("…", started.Summary);
    }

    [Fact]
    public void Parse_RateLimitRejected_PublishesErrorWithResetTime()
    {
        // Arrange
        var parser = CreateParser();
        const string Line = """{"type":"rate_limit_event","rate_limit_info":{"status":"rejected","rateLimitType":"five_hour","resetsAt":1794051600}}""";

        // Act
        var log = Assert.IsType<LogEmitted>(Assert.Single(Parse(parser, Line)));

        // Assert
        Assert.Equal(LogLevel.Error, log.Level);
        Assert.Equal("Claude's 5-hour usage limit is reached. It resets 2026-11-07 11:40 UTC.", log.Text);
    }

    [Fact]
    public void Parse_RateLimitWarningAfterAllowed_IsReportedAgain()
    {
        // Arrange
        var parser = CreateParser();
        const string Warning = """{"type":"rate_limit_event","rate_limit_info":{"status":"allowed_warning","rateLimitType":"seven_day","utilization":0.8}}""";
        const string Allowed = """{"type":"rate_limit_event","rate_limit_info":{"status":"allowed"}}""";

        // Act
        var first = Parse(parser, Warning);
        var repeated = Parse(parser, Warning);
        var allowed = Parse(parser, Allowed);
        var again = Parse(parser, Warning);

        // Assert
        Assert.Single(first);
        Assert.Empty(repeated);
        Assert.Empty(allowed);
        Assert.Single(again);
    }

    [Fact]
    public void Parse_DifferentSessionId_ReportsNewSessionAndRestartsCost()
    {
        // Arrange
        var parser = CreateParser();
        Parse(parser, """{"type":"system","subtype":"init","session_id":"a","model":"m"}""");
        Parse(parser, """{"type":"result","is_error":false,"total_cost_usd":0.5}""");

        // Act
        var started = Parse(parser, """{"type":"system","subtype":"init","session_id":"b","model":"m"}""");
        var result = Parse(parser, """{"type":"result","is_error":false,"total_cost_usd":0.2}""");

        // Assert
        Assert.Equal(new AgentSessionStarted("b", "m"), Assert.Single(started));
        Assert.Equal(0.2m, Assert.IsType<AgentTurnCompleted>(Assert.Single(result)).CostUsd);
    }

    private static ClaudeStreamParser CreateParser(int maxEventBytes = 16 * 1024, bool resumingSession = false)
    {
        return new ClaudeStreamParser(ProjectPath, maxEventBytes, resumingSession);
    }

    private static List<CanopyEvent> Parse(ClaudeStreamParser parser, string line)
    {
        var output = new List<CanopyEvent>();
        parser.Parse(Encoding.UTF8.GetBytes(line), output);
        return output;
    }

    private static List<CanopyEvent> ParseFixture(ClaudeStreamParser parser, string name)
    {
        var output = new List<CanopyEvent>();
        foreach (var line in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", name)))
        {
            var outcome = parser.Parse(Encoding.UTF8.GetBytes(line), output);
            Assert.NotEqual(ParseOutcome.Malformed, outcome);
        }

        // AgentToolStarted.Input must outlive the parsed document.
        foreach (var canopyEvent in output)
        {
            if (canopyEvent is AgentToolStarted started)
            {
                Assert.NotEqual(JsonValueKind.Undefined, started.Input.ValueKind);
            }
        }

        return output;
    }
}
