using System.Text.Json;
using GroveGames.Canopy.Agents;
using GroveGames.Canopy.Commands;
using GroveGames.Canopy.Engines;
using GroveGames.Canopy.Events;
using GroveGames.Canopy.Serialization;
using Microsoft.Extensions.Logging;

namespace GroveGames.Canopy.Tests.Serialization;

public sealed class CanopyJsonContextTests
{
    public static TheoryData<CanopyEvent, string> Events => new()
    {
        { new PromptSubmitted("make the raid timer 90s"), "prompt.submitted" },
        { new AgentStateChanged(AgentState.Working, "session-1"), "agent.state" },
        { new AgentSessionStarted("session-1", "claude-opus-5-5"), "agent.session" },
        { new AgentMessage("Done. Press **Play**."), "agent.message" },
        { new AgentToolStarted("toolu_01", "Edit", "Assets/Scripts/Player/JumpConfig.cs", ParseElement("""{"file_path":"Assets/Scripts/Player/JumpConfig.cs","nested":[1,true,null]}""")), "agent.tool.started" },
        { new AgentToolCompleted("toolu_01", false, "12 lines changed"), "agent.tool.completed" },
        { new AgentTurnCompleted(false, 4200, 3, 0.0125m), "agent.turn.completed" },
        { new AgentTurnCompleted(true, null, null, null), "agent.turn.completed" },
        { new EngineStateChanged(EngineState.Error, "CS0103: name 'jump' does not exist"), "engine.state" },
        { new EngineActionCompleted("play", true, ""), "engine.action.completed" },
        { new LogEmitted(LogLevel.Warning, "claude-code", "stderr line"), "log" },
        { new EventsTruncated(42), "events.truncated" },
    };

    public static TheoryData<string, ClientCommand> Commands => new()
    {
        { """{"type":"prompt","text":"make the player jump 20% higher"}""", new SubmitPrompt("make the player jump 20% higher") },
        { """{"type":"interrupt"}""", new InterruptAgent() },
        { """{"type":"action","actionId":"play"}""", new RunEngineAction("play") },
    };

    [Theory]
    [MemberData(nameof(Events))]
    public void Serialize_Event_WritesDiscriminatorFirst(CanopyEvent canopyEvent, string discriminator)
    {
        // Act
        var json = JsonSerializer.Serialize(canopyEvent, CanopyJsonContext.Default.CanopyEvent);

        // Assert
        Assert.StartsWith("{\"type\":\"" + discriminator + "\"", json);
    }

    [Theory]
    [MemberData(nameof(Events))]
    public void Deserialize_SerializedEvent_RoundTripsTypeAndContent(CanopyEvent canopyEvent, string discriminator)
    {
        // Arrange
        var json = JsonSerializer.Serialize(canopyEvent, CanopyJsonContext.Default.CanopyEvent);

        // Act
        var roundTripped = JsonSerializer.Deserialize(json, CanopyJsonContext.Default.CanopyEvent);
        var reserialized = JsonSerializer.Serialize(roundTripped, CanopyJsonContext.Default.CanopyEvent);

        // Assert
        Assert.NotNull(discriminator);
        Assert.IsType(canopyEvent.GetType(), roundTripped);
        Assert.Equal(json, reserialized);
    }

    [Fact]
    public void Serialize_Envelope_MatchesWireFormat()
    {
        // Arrange
        var timestamp = new DateTimeOffset(2026, 11, 7, 10, 15, 3, 120, TimeSpan.Zero);
        var envelope = new EventEnvelope(42, timestamp, new AgentStateChanged(AgentState.Working, null));

        // Act
        var json = JsonSerializer.Serialize(envelope, CanopyJsonContext.Default.EventEnvelope);

        // Assert
        Assert.Equal(
            """{"sequence":42,"timestamp":"2026-11-07T10:15:03.12+00:00","event":{"type":"agent.state","state":"working","sessionId":null}}""",
            json);
    }

    [Fact]
    public void Serialize_LogLevel_WritesCamelCaseString()
    {
        // Act
        var json = JsonSerializer.Serialize<CanopyEvent>(
            new LogEmitted(LogLevel.Critical, "canopy", "x"),
            CanopyJsonContext.Default.CanopyEvent);

        // Assert
        Assert.Contains("\"level\":\"critical\"", json);
    }

    [Theory]
    [MemberData(nameof(Commands))]
    public void Deserialize_Command_ReturnsExpectedCommand(string json, ClientCommand expected)
    {
        // Act
        var command = JsonSerializer.Deserialize(json, CanopyJsonContext.Default.ClientCommand);

        // Assert
        Assert.Equal(expected, command);
    }

    [Theory]
    [MemberData(nameof(Commands))]
    public void Serialize_Command_RoundTripsToSameJson(string json, ClientCommand expected)
    {
        // Act
        var serialized = JsonSerializer.Serialize(expected, CanopyJsonContext.Default.ClientCommand);

        // Assert
        Assert.Equal(json, serialized);
    }

    [Fact]
    public void Deserialize_CommandWithTypeNotFirst_Succeeds()
    {
        // Act
        var command = JsonSerializer.Deserialize("""{"actionId":"stop","type":"action"}""", CanopyJsonContext.Default.ClientCommand);

        // Assert
        Assert.Equal(new RunEngineAction("stop"), command);
    }

    [Fact]
    public void Deserialize_UnknownCommandType_Throws()
    {
        // Act
        var exception = Record.Exception(
            () => JsonSerializer.Deserialize("""{"type":"reboot"}""", CanopyJsonContext.Default.ClientCommand));

        // Assert
        Assert.IsType<JsonException>(exception, exactMatch: false);
    }

    private static JsonElement ParseElement(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
