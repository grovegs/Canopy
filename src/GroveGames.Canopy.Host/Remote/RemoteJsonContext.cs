using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Remote;

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(ImmutableArray<RemotePeer>))]
[JsonSerializable(typeof(RemoteHello))]
[JsonSerializable(typeof(RemoteWelcome))]
internal sealed partial class RemoteJsonContext : JsonSerializerContext;
