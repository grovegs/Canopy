using System.Buffers;
using System.Text;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Agents.Claude;

namespace GroveGames.Canopy.Host.Tests.Agents.Claude;

public sealed class ClaudeStreamParserTests
{
    private static List<AgentEvent> ParseRecording(ClaudeStreamParser parser, string name)
    {
        var events = new List<AgentEvent>();

        foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Agents", "Claude", "Recordings", name)))
        {
            parser.Parse(new ReadOnlySequence<byte>(Encoding.UTF8.GetBytes(line)), events);
        }

        return events;
    }

    private static List<AgentEvent> ParseLine(string line)
    {
        var events = new List<AgentEvent>();
        new ClaudeStreamParser(new AgentUsage()).Parse(new ReadOnlySequence<byte>(Encoding.UTF8.GetBytes(line)), events);
        return events;
    }

    private static string JoinText(List<AgentEvent> events)
    {
        return string.Concat(events.Where(e => e.Kind == AgentEventKind.TextReceived).Select(e => e.Text));
    }

    [Fact]
    public void Parse_AllowedWrite_ProducesTheConversationOnce()
    {
        var events = ParseRecording(new ClaudeStreamParser(new AgentUsage()), "allowed-write.jsonl");

        Assert.Equal("I will change the file.Done. The **jump** is higher now.\n\n```csharp\nvar jump = 12;\n```\n", JoinText(events));
        Assert.Equal(2, events.Count(e => e.Kind == AgentEventKind.MessageCompleted));
        Assert.Equal("Editing Player.cs", Assert.Single(events, e => e.Kind == AgentEventKind.ToolStarted).Title);
        Assert.Equal(AgentEventKind.TurnCompleted, events[^1].Kind);
        Assert.False(events[^1].IsError);
    }

    [Fact]
    public void Parse_PermissionRequest_ShowsEverythingTheUserApproves()
    {
        var parser = new ClaudeStreamParser(new AgentUsage());

        var permission = Assert.Single(ParseRecording(parser, "denied-write.jsonl"), e => e.Kind == AgentEventKind.PermissionRequested);

        Assert.Equal("Edit Player.cs?", permission.Title);
        Assert.Equal("/game/Player.cs\n\n// jump = 12\n", permission.Text);
        Assert.True(permission.CanAlwaysAllow);
        Assert.True(parser.TryTakePermission(permission.Id, out _));
        Assert.False(parser.TryTakePermission(permission.Id, out _));
    }

    [Fact]
    public void Parse_Interrupted_EndsTheTurnWithoutAnError()
    {
        var events = ParseRecording(new ClaudeStreamParser(new AgentUsage()), "interrupted.jsonl");

        Assert.Equal(AgentEventKind.TurnCompleted, events[^1].Kind);
        Assert.False(events[^1].IsError);
        Assert.DoesNotContain("interrupted by user", JoinText(events));
    }

    [Fact]
    public void Parse_SignedOut_AsksForSignInInsteadOfShowingTheText()
    {
        var events = ParseRecording(new ClaudeStreamParser(new AgentUsage()), "signed-out.jsonl");

        Assert.Contains(events, e => e.Kind == AgentEventKind.SignInRequired);
        Assert.Empty(JoinText(events));
    }

    [Fact]
    public void Parse_Start_TellsTheSessionId()
    {
        var events = ParseRecording(new ClaudeStreamParser(new AgentUsage()), "allowed-write.jsonl");

        Assert.NotEmpty(Assert.Single(events, e => e.Kind == AgentEventKind.SessionStarted).Id);
    }

    [Fact]
    public void Parse_UnknownSession_IsLostInsteadOfAnError()
    {
        var events = ParseRecording(new ClaudeStreamParser(new AgentUsage()), "unknown-session.jsonl");

        Assert.Equal(AgentEventKind.SessionLost, Assert.Single(events).Kind);
    }

    [Fact]
    public void Parse_UnknownTool_ShowsItsWholeInput()
    {
        var events = ParseLine("""{"type":"control_request","request_id":"1","request":{"subtype":"can_use_tool","tool_name":"mcp__x__drop","input":{"table":"users"}}}""");

        Assert.Equal("""{"table":"users"}""", Assert.Single(events).Text);
        Assert.False(events[0].CanAlwaysAllow);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"type":"something_new"}""")]
    [InlineData("""{"type":"assistant","message":{}}""")]
    [InlineData("""{"type":"assistant","parent_tool_use_id":"toolu_1","message":{"content":[{"type":"text","text":"helper"}]}}""")]
    public void Parse_LineThatIsNotForTheUser_ProducesNothing(string line)
    {
        Assert.Empty(ParseLine(line));
    }

    [Theory]
    [InlineData("auto", "auto", 0, 0)]
    [InlineData("auto", "default", 1, 1)]
    [InlineData("manual", "default", 0, 0)]
    [InlineData("", "default", 0, 0)]
    public void Parse_FirstMode_TellsWhenItIsNotTheChosenOne(string chosen, string reported, int changes, int notices)
    {
        var parser = new ClaudeStreamParser(new AgentUsage(), chosen);
        var events = new List<AgentEvent>();
        var line = Encoding.UTF8.GetBytes($$"""{"type":"system","subtype":"init","permissionMode":"{{reported}}","session_id":"s"}""");

        parser.Parse(new ReadOnlySequence<byte>(line), events);
        parser.Parse(new ReadOnlySequence<byte>(line), events);

        Assert.Equal(changes, events.Count(static e => e is { Kind: AgentEventKind.SettingChanged, Id: "mode", Text: "manual" }));
        Assert.Equal(notices, events.Count(static e => e.Kind == AgentEventKind.Notice));
    }

    [Fact]
    public void Parse_PlanAgreed_TellsThatTheModeChanged()
    {
        var parser = new ClaudeStreamParser(new AgentUsage());
        var events = new List<AgentEvent>();

        foreach (var line in new[]
        {
            """{"type":"system","subtype":"init","permissionMode":"plan","session_id":"s"}""",
            """{"type":"control_request","request_id":"p","request":{"subtype":"can_use_tool","tool_name":"ExitPlanMode","input":{"plan":"1. Slow the goblins","planFilePath":"/plans/a.md"}}}""",
            """{"type":"system","subtype":"status","status":null,"permissionMode":"default","session_id":"s"}""",
            """{"type":"system","subtype":"init","permissionMode":"default","session_id":"s"}""",
        })
        {
            parser.Parse(new ReadOnlySequence<byte>(Encoding.UTF8.GetBytes(line)), events);
        }

        var permission = Assert.Single(events, static e => e.Kind == AgentEventKind.PermissionRequested);
        Assert.Equal("1. Slow the goblins", permission.Text);
        var changed = Assert.Single(events, static e => e.Kind == AgentEventKind.SettingChanged);
        Assert.Equal(("mode", "manual"), (changed.Id, changed.Text));
    }

    [Theory]
    [InlineData("""{"type":"conversation_reset","trigger":"clear","session_id":"s"}""", 1)]
    [InlineData("""{"type":"system","subtype":"compact_boundary","compact_metadata":{"trigger":"manual"}}""", 1)]
    [InlineData("""{"type":"system","subtype":"compact_boundary","compact_metadata":{"trigger":"auto"}}""", 0)]
    public void Parse_CommandThatChangesTheConversation_SaysSo(string line, int expected)
    {
        Assert.Equal(expected, ParseLine(line).Count(static e => e.Kind == AgentEventKind.Notice));
    }
}
