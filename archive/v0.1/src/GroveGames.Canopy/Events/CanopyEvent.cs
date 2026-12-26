using System.Text.Json;
using System.Text.Json.Serialization;
using GroveGames.Canopy.Agents;
using GroveGames.Canopy.Engines;
using Microsoft.Extensions.Logging;

namespace GroveGames.Canopy.Events;

/// <summary>
/// Base type for everything the session reports. Serialized with a <c>type</c> discriminator.
/// Discriminators are part of the wire protocol: new types are additive, existing ones are never renamed.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(PromptSubmitted), "prompt.submitted")]
[JsonDerivedType(typeof(AgentStateChanged), "agent.state")]
[JsonDerivedType(typeof(AgentSessionStarted), "agent.session")]
[JsonDerivedType(typeof(AgentMessage), "agent.message")]
[JsonDerivedType(typeof(AgentToolStarted), "agent.tool.started")]
[JsonDerivedType(typeof(AgentToolCompleted), "agent.tool.completed")]
[JsonDerivedType(typeof(AgentTurnCompleted), "agent.turn.completed")]
[JsonDerivedType(typeof(EngineStateChanged), "engine.state")]
[JsonDerivedType(typeof(EngineActionCompleted), "engine.action.completed")]
[JsonDerivedType(typeof(LogEmitted), "log")]
[JsonDerivedType(typeof(EventsTruncated), "events.truncated")]
public abstract record CanopyEvent;

/// <summary>The agent accepted a prompt.</summary>
public sealed record PromptSubmitted(string Text) : CanopyEvent;

/// <summary>The agent changed state.</summary>
public sealed record AgentStateChanged(AgentState State, string? SessionId) : CanopyEvent;

/// <summary>The agent started or resumed a session.</summary>
public sealed record AgentSessionStarted(string SessionId, string? Model) : CanopyEvent;

/// <summary>Text from the agent, as markdown.</summary>
public sealed record AgentMessage(string Text) : CanopyEvent;

/// <summary>The agent started a tool call.</summary>
/// <param name="CallId">Provider-specific id that pairs the call with its completion.</param>
/// <param name="Tool">Tool name, for example <c>Edit</c>.</param>
/// <param name="Summary">One-line human summary (command, file path or pattern), so the client never parses tool input.</param>
/// <param name="Input">Raw tool input, for clients that want to show details.</param>
public sealed record AgentToolStarted(string CallId, string Tool, string Summary, JsonElement Input) : CanopyEvent;

/// <summary>A tool call finished.</summary>
public sealed record AgentToolCompleted(string CallId, bool IsError, string Output) : CanopyEvent;

/// <summary>The agent finished a turn.</summary>
public sealed record AgentTurnCompleted(bool IsError, long? DurationMs, int? Turns, decimal? CostUsd) : CanopyEvent;

/// <summary>The engine changed state.</summary>
public sealed record EngineStateChanged(EngineState State, string? Detail) : CanopyEvent;

/// <summary>An engine action finished.</summary>
public sealed record EngineActionCompleted(string ActionId, bool Success, string Output) : CanopyEvent;

/// <summary>A log line from the session or a provider.</summary>
public sealed record LogEmitted(LogLevel Level, string Source, string Text) : CanopyEvent;

/// <summary>
/// Sent to a subscriber whose requested position is no longer in the replay buffer (too old, or
/// ahead of the hub after a restart). Events before <paramref name="FirstAvailableSequence"/> are lost.
/// </summary>
public sealed record EventsTruncated(long FirstAvailableSequence) : CanopyEvent;
