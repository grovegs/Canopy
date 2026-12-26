using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Commands;

/// <summary>
/// A command sent from the phone. Serialized with a <c>type</c> discriminator.
/// New commands are additive; existing discriminators are never renamed.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(SubmitPrompt), "prompt")]
[JsonDerivedType(typeof(InterruptAgent), "interrupt")]
[JsonDerivedType(typeof(RunEngineAction), "action")]
public abstract record ClientCommand;

/// <summary>Send a prompt to the agent.</summary>
public sealed record SubmitPrompt(string Text) : ClientCommand;

/// <summary>Stop the agent's current turn.</summary>
public sealed record InterruptAgent : ClientCommand;

/// <summary>Run one of the engine's actions.</summary>
public sealed record RunEngineAction(string ActionId) : ClientCommand;
