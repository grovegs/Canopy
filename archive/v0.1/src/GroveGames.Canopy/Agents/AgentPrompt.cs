using System.Collections.Immutable;

namespace GroveGames.Canopy.Agents;

/// <summary>A prompt sent to the agent.</summary>
public sealed record AgentPrompt(string Text, ImmutableArray<AgentAttachment> Attachments);

/// <summary>A file attached to a prompt, such as an image.</summary>
public sealed record AgentAttachment(string MediaType, ReadOnlyMemory<byte> Data);
