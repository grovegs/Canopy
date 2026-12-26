# Canopy — Design Document

|                  |                        |
| ---------------- | ---------------------- |
| **Product**      | Canopy, by Grove Games |
| **Repository**   | `grovegs/Canopy`       |
| **Status**       | Draft v0.1             |
| **Author**       | Onur Tanrıkulu         |
| **Last updated** | 2026-11-07             |

> Develop and play-test your game from your phone. Canopy runs next to your engine on your dev machine and gives you, in one mobile page, a live view of the running game, a chat with a coding agent working on the project, and the engine controls you need (Play, Stop, Recompile).

---

## 1. Goals and non-goals

### Goals

1. **One screen on the phone.** Live game view, agent chat, and engine controls together. No app switching.
2. **Live game view, not screenshots.** Real-time video at 30 fps or more, with touch input going back into the game.
3. **Extensible agents and engines.** The core knows nothing about Claude Code or Unity. v1 ships one agent (Claude Code) and one engine (Unity). Adding Codex CLI or Godot later means adding a project and one registration line, without touching the core or the phone client.
4. **Works from anywhere.** Home Wi-Fi and mobile data, with nothing to install on the phone except the PWA.
5. **Small and fast to run.** A single native executable (`canopy`) built with .NET Native AOT. It starts in milliseconds, needs no runtime install, and has a small memory footprint.
6. **Secure by default.** Never reachable without authentication. The agent can edit your project, so the page is treated as remote code execution.

### Non-goals (v1)

- Multi-user collaboration. One owner, possibly on several devices at once, all sharing one session.
- Running engines or agents in the cloud. Everything runs on the developer's own machine.
- A general remote desktop. Only the game view is streamed, not the whole Editor.
- Loading third-party plugins at runtime. Providers are compiled in (see §11.1).
- Replacing the Claude app or Claude Code's own Remote Control.

---

## 2. User experience

```
┌──────────────────────────────┐
│ ● Canopy   [▶][■][⟳]     ⇵  │  status dot, engine actions, layout toggle
├──────────────────────────────┤
│                              │
│        LIVE GAME VIEW        │  WebRTC video, touch goes to the game
│                              │
├──────────────────────────────┤
│ you: make the raid timer 90s │
│ ⚙ Edit RaidConfig.cs         │  tool calls, collapsible
│ ↳ result (12 lines)          │
│ Claude: Done. Press Play…    │
│ 4.2s · 3 turns               │
├──────────────────────────────┤
│ [ Ask the agent…     ] [Send]│
└──────────────────────────────┘
```

- **Layouts:** split (default), game only, and chat only. The choice is remembered per device.
- **Engine actions** come from the engine adapter. The client never hard-codes Unity.
- **Status:** connection, agent state (idle or working), and engine state (ready, compiling, playing, safe mode).
- **Reconnect is lossless.** Locking the phone or losing signal doesn't lose the conversation: on reconnect the client asks for events after the last one it saw.
- **Installable** as a PWA ("Add to Home Screen"), full screen, with the screen kept awake while it's open.

### Primary scenario (end-to-end acceptance test)

From a phone on mobile data: open Canopy, ask _"make the player jump 20% higher"_, watch the agent edit code, tap **Recompile** and then **Play**, see the game running live, and tap the screen to jump. All of this happens without touching the Mac.

---

## 3. Architecture

```
                       Phone (PWA)
                           │  HTTPS + WSS (one hostname)
                           ▼
              Cloudflare Tunnel + Cloudflare Access
                           │
┌──────────────────────────┼─────────────────────────────────────────┐
│ Dev machine              ▼                                         │
│   canopy (GroveGames.Canopy.Server, Native AOT, 127.0.0.1:5080)     │
│   ├── /                     PWA (embedded static files)            │
│   ├── /api/config           agent + engine description             │
│   ├── /api/ws               event stream + commands (WebSocket)    │
│   └── /gameview/*           reverse proxy → engine's game view     │
│          │                                                         │
│   CanopySession (core)                                             │
│   ├── IAgent  ── ClaudeCodeAgent ── `claude -p` (stream-json)      │
│   ├── IEngine ── UnityEngine ────── `unity` CLI ──► Unity Editor   │
│   └── EventHub (sequence numbers, replay buffer)                   │
│                                                                    │
│   Unity Editor + com.grovegames.canopy (streaming rig in Play Mode)│
│   Render Streaming signaling (WebApp sidecar, 127.0.0.1:8080)      │
└────────────────────────────────────────────────────────────────────┘
        ▲
        └──── WebRTC video + DataChannel input: phone ⇄ Unity Editor
              (direct, or relayed through Cloudflare TURN)
```

### Transports

| Traffic                      | Transport             | Why                                                              |
| ---------------------------- | --------------------- | ---------------------------------------------------------------- |
| Game video                   | WebRTC video track    | UDP and hardware encoding. Nothing else gets this latency.       |
| Touch input to the game      | WebRTC DataChannel    | Already open next to the video, and peer-to-peer.                |
| Chat, events, engine actions | Plain WebSocket, JSON | Small messages and server push. Native AOT friendly. One client. |
| Config and static files      | HTTP                  |                                                                  |

The control channel adds roughly a millisecond, while agent latency is measured in seconds. The protocol was chosen for simplicity, not speed (see §13).

---

## 4. Solution layout

This follows the GroveGames repo conventions (see `BehaviourTree`): `PackageName` is the core and `PackageName.X` is an extension.

```
Canopy/
├── Canopy.slnx
├── CLAUDE.md
├── Directory.Build.props
├── global.json
├── docs/
│   ├── design.md                        ← this file
│   └── spike/                           ← throwaway prototype, reference only
├── src/
│   ├── GroveGames.Canopy/                       core: abstractions, events, session, hub
│   ├── GroveGames.Canopy.Agents.ClaudeCode/     agent provider
│   ├── GroveGames.Canopy.Engines.Unity/         engine provider (host side, .NET)
│   ├── GroveGames.Canopy.Server/                host executable `canopy` + wwwroot
│   └── GroveGames.Canopy.Unity/
│       └── Packages/com.grovegames.canopy/      UPM Editor package (in-engine side)
└── tests/
    ├── GroveGames.Canopy.Tests/
    ├── GroveGames.Canopy.Agents.ClaudeCode.Tests/
    ├── GroveGames.Canopy.Engines.Unity.Tests/
    └── GroveGames.Canopy.Server.Tests/
```

### Naming rules

- `GroveGames.Canopy.Agents.<Name>` is a host-side agent provider (.NET, runs inside `canopy`).
- `GroveGames.Canopy.Engines.<Name>` is a host-side engine provider (.NET, runs inside `canopy`).
- `GroveGames.Canopy.<Engine>` is code that runs **inside** the engine (UPM package, Godot addon), following the existing `GroveGames.X.Unity` convention.
- Provider ids are kebab-case: `claude-code`, `unity`.

### Dependency rules (enforced in review)

```
Server ──► Agents.ClaudeCode ──► Canopy (core)
       └─► Engines.Unity ──────► Canopy (core)
```

- The **core** references only BCL and host-neutral `Microsoft.Extensions.*` packages (abstractions, Options, and the configuration binder its `AddCanopy` needs for source-generated binding). It has no ASP.NET Core and no provider references. On `net11.0` the abstractions and Options come with the shared framework, so the core lists only `Configuration.Binder` and `Options.ConfigurationExtensions`.
- **Providers** reference only the core. A provider must never reference another provider.
- **Server** is the only project that knows the concrete providers, and only in its registration code.
- The **phone client** knows only the neutral protocol (§6). It contains no Claude- or Unity-specific code.

### Target frameworks

All .NET projects target `net11.0` only, with `IsAotCompatible=true`, set once in the root `Directory.Build.props`. The `netstandard2.1` target used by other GroveGames packages isn't needed: the Unity package doesn't consume the core, it is plain Editor C#.

`global.json` pins SDK `11.0.100-rc.3.26522.148` with `allowPrerelease`, because .NET 11 was still a go-live release candidate when M0 started (2026-11-07). Move the pin to the GA SDK once it ships. .NET 11 is an STS release; .NET 10 (LTS) was the alternative.

Whatever the version, the SDK must include the patched runtime for CVE-2026-111497 (a Brotli out-of-bounds write); on .NET 10 that is SDK 10.0.403 / runtime 10.0.14 or later. The advisory also covers the NativeAOT runtime packs compiled into `canopy`, so update the SDK rather than pinning `Microsoft.DotNet.ILCompiler` alone. NuGet audit during restore confirms it.

---

## 5. Core abstractions (`GroveGames.Canopy`)

The snippets below are the intended public shape. Names and members may change during implementation, but the boundaries should not.

### 5.1 Agents

```csharp
namespace GroveGames.Canopy.Agents;

/// <summary>Creates agents. One per agent kind; registered in DI.</summary>
public interface IAgentProvider
{
    string Id { get; }            // "claude-code"
    string DisplayName { get; }   // "Claude Code"
    AgentCapabilities Capabilities { get; }
    IAgent Create(AgentContext context);
}

[Flags]
public enum AgentCapabilities
{
    None = 0,
    Interrupt = 1 << 0,          // can stop the current turn
    Resume = 1 << 1,             // can continue a previous session by id
    ImageInput = 1 << 2,         // accepts images in prompts (e.g. a game view frame)
    PermissionPrompts = 1 << 3,  // can ask the user to approve a tool call (§7.5)
}

public sealed record AgentContext(
    string WorkingDirectory,     // the game project
    string? Instructions,        // extra system instructions, contributed by the engine
    IEventSink Events);

public interface IAgent : IAsyncDisposable
{
    AgentState State { get; }
    string? SessionId { get; }

    ValueTask StartAsync(string? resumeSessionId, CancellationToken cancellationToken);
    ValueTask SendAsync(AgentPrompt prompt, CancellationToken cancellationToken);
    ValueTask InterruptAsync(CancellationToken cancellationToken);
}

public enum AgentState { Stopped, Starting, Idle, Working }

public sealed record AgentPrompt(string Text, ImmutableArray<AgentAttachment> Attachments);

public sealed record AgentAttachment(string MediaType, ReadOnlyMemory<byte> Data);
```

Contract notes:

- An agent **reports everything through `IEventSink`**: text, tool calls, results, state changes, and turn completion. It never talks to the network or the UI directly.
- `SendAsync` returns once the prompt is **accepted**, not when the turn finishes. Completion arrives as an `AgentTurnCompleted` event.
- If the underlying process dies, the agent moves to `Stopped`, and the next `SendAsync` restarts it, resuming the session when `Resume` is supported.
- Prompts are serialized: a second prompt while `Working` is queued by the agent, or rejected with a clear event if the agent can't queue.

### 5.2 Engines

```csharp
namespace GroveGames.Canopy.Engines;

public interface IEngineProvider
{
    string Id { get; }            // "unity"
    string DisplayName { get; }   // "Unity"
    IEngine Create(EngineContext context);
}

public sealed record EngineContext(string ProjectPath, IEventSink Events);

public interface IEngine : IAsyncDisposable
{
    /// <summary>Buttons shown on the phone. Stable for the lifetime of the engine.</summary>
    ImmutableArray<EngineAction> Actions { get; }

    /// <summary>Where the live game view is served from, or null if the engine has none.</summary>
    GameViewEndpoint? GameView { get; }

    /// <summary>Text appended to the agent's system instructions (how to drive this engine).</summary>
    string? AgentInstructions { get; }

    /// <summary>Starts sidecars (e.g. a signaling server) and status monitoring.</summary>
    ValueTask StartAsync(CancellationToken cancellationToken);

    ValueTask<EngineStatus> GetStatusAsync(CancellationToken cancellationToken);
    ValueTask<EngineActionResult> RunActionAsync(string actionId, CancellationToken cancellationToken);
}

public sealed record EngineAction(string Id, string Label, EngineActionKind Kind);

/// <summary>Lets the client pick an icon; anything else is Custom.</summary>
public enum EngineActionKind { Custom, Play, Stop, Pause, Recompile, Refresh }

public sealed record EngineActionResult(bool Success, string Output);

public sealed record EngineStatus(EngineState State, string? Detail);

public enum EngineState { Unavailable, Loading, Compiling, Ready, Playing, Paused, Error }

public sealed record GameViewEndpoint(Uri Upstream, string PagePath);
```

Contract notes:

- The engine **contributes instructions to the agent** (`AgentInstructions`). This is how the agent learns, for example, that it should drive the Unity Editor through the `unity` CLI rather than hand-editing scene YAML. The session passes them to `AgentContext.Instructions`.
- Engine state changes are published as `EngineStateChanged` events. Polling, if needed, is the engine's job, not the host's.
- `RunActionAsync` is serialized per engine: a second tap waits instead of racing the first.

### 5.3 Events

All output flows through one neutral event model. It is what the phone renders, what the replay buffer stores, and what tests assert on.

```csharp
namespace GroveGames.Canopy.Events;

public interface IEventSink
{
    void Publish(CanopyEvent canopyEvent);
}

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

public sealed record PromptSubmitted(string Text) : CanopyEvent;
public sealed record AgentStateChanged(AgentState State, string? SessionId) : CanopyEvent;
public sealed record AgentSessionStarted(string SessionId, string? Model) : CanopyEvent;
public sealed record AgentMessage(string Text) : CanopyEvent;                  // markdown
public sealed record AgentToolStarted(string CallId, string Tool, string Summary, JsonElement Input) : CanopyEvent;
public sealed record AgentToolCompleted(string CallId, bool IsError, string Output) : CanopyEvent;
public sealed record AgentTurnCompleted(bool IsError, long? DurationMs, int? Turns, decimal? CostUsd) : CanopyEvent;
public sealed record EngineStateChanged(EngineState State, string? Detail) : CanopyEvent;
public sealed record EngineActionCompleted(string ActionId, bool Success, string Output) : CanopyEvent;
public sealed record LogEmitted(LogLevel Level, string Source, string Text) : CanopyEvent;
public sealed record EventsTruncated(long FirstAvailableSequence) : CanopyEvent;     // replay gap marker (§5.4)
```

Rules:

- **New event types are additive.** Clients ignore unknown `type` values. Renaming a discriminator is a breaking change.
- `AgentToolStarted.Summary` is a one-line human summary (the command, file path, or pattern) produced by the provider, so the client never has to understand tool-specific input.
- Large outputs are truncated by the provider (default 16 KB per event) with a marker. The phone is not a log viewer.

### 5.4 Event hub

```csharp
public sealed record EventEnvelope(long Sequence, DateTimeOffset Timestamp, CanopyEvent Event);
```

`EventHub : IEventHub` (`IEventHub : IEventSink`)

- Assigns a monotonically increasing `Sequence` and a timestamp to every event.
- Keeps a bounded ring buffer (default 1,000 events) for replay.
- `Subscribe(long afterSequence)` returns an `IEventSubscription` (`Reader`, `IsOverflowed`, `Dispose` to unsubscribe). Its `ChannelReader<EventEnvelope>` first replays buffered events with `Sequence > afterSequence`, then streams live events. It has no gap or duplicate between replay and live: replay and registration happen under the same lock as `Publish`. The design originally returned a bare `ChannelReader`, but a reader alone can't unsubscribe, so a closed socket would leak its subscriber.
- Each subscriber has a bounded channel (capacity = buffer size + 1 + `History:SubscriberBufferSize`, default 256, so a full replay always fits). A slow subscriber is disconnected (`IsOverflowed = true`, reader completes), not allowed to block publishers; it reconnects and replays.
- If `afterSequence` is older than the buffer **or ahead of the hub's last sequence** (the client saw a previous run of `canopy`), the subscriber first gets an `events.truncated` envelope and then everything from the oldest buffered event. The marker's envelope sequence is `FirstAvailableSequence - 1`, so a client that stores "last sequence seen" resumes correctly. Without the "ahead" case, a client reconnecting after a server restart would wait forever for sequence numbers the new process won't reach.
- Events published after the hub is disposed are dropped, so providers shutting down never throw.
- `TimeProvider` is injected for deterministic tests.

### 5.5 Session

`CanopySession` is host-neutral and lives in the core, so it can be tested without ASP.NET.

- Created with the selected `IAgentProvider`, `IEngineProvider`, `WorkspaceOptions`, and the hub.
- Startup order: create the engine, `engine.StartAsync`, create the agent with `engine.AgentInstructions`, `agent.StartAsync(resume: last session id, if persisted)`.
- `HandleAsync(ClientCommand)` dispatches phone commands to the agent or engine. Failures are published as events, never thrown to the socket loop: agent errors as `LogEmitted(Error)`, and engine actions always end in `EngineActionCompleted`, even when unknown or failing, so the phone's button stops spinning. Blank prompts and interrupts the agent can't do produce a warning.
- It persists the last agent session id through `ISessionStateStore` (default `FileSessionStateStore`, `~/.canopy/state.json`, keyed by the full project path), so restarting `canopy` continues the same conversation. The session wraps the sink it hands to providers and picks `AgentSessionStarted` off the stream, so agents don't need to know about persistence. Writes go through a one-slot channel off the publish path, and the latest id wins.
- `AddCanopy` registers it as `ICanopySession`, choosing providers by `Canopy:Agent` / `Canopy:Engine`. An unknown or duplicate id fails with the list of registered ids.

### 5.6 Commands (phone to server)

```csharp
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(SubmitPrompt), "prompt")]
[JsonDerivedType(typeof(InterruptAgent), "interrupt")]
[JsonDerivedType(typeof(RunEngineAction), "action")]
public abstract record ClientCommand;

public sealed record SubmitPrompt(string Text) : ClientCommand;
public sealed record InterruptAgent : ClientCommand;
public sealed record RunEngineAction(string ActionId) : ClientCommand;
```

### 5.7 Process helpers

Both v1 providers wrap CLIs, so the core offers two small, testable abstractions:

- `ICommandRunner.RunAsync(CommandSpec, CancellationToken) → CommandResult(ExitCode, StandardOutput, StandardError, TimedOut)` for one-shot commands (`unity command …`).
- `IProcessHost.Start(ProcessSpec) → IHostedProcess` (stdin writer, line-based stdout and stderr readers, exit task, kill tree) for long-lived processes (`claude -p`). Output lines are UTF-8 `ReadOnlyMemory<byte>` without the terminator, so the stream-json parser can read them with `Utf8JsonReader` without first decoding to a string. Lines are split from one pooled buffer. The line channels are bounded and apply back-pressure to the child process rather than dropping output: losing an agent event is worse than slowing the agent.

Providers depend on these interfaces, and tests substitute private nested test doubles (no mocking frameworks, per house rules). `ProcessSpec` uses `ArgumentList`, never a joined argument string.

---

## 6. Wire protocol

### 6.1 Endpoints

| Endpoint              | Method          | Purpose                                                         |
| --------------------- | --------------- | --------------------------------------------------------------- |
| `/`                   | GET             | PWA (embedded static files)                                     |
| `/api/config`         | GET             | Session description (below)                                     |
| `/api/ws?after={seq}` | WebSocket       | Event stream (server to client) and commands (client to server) |
| `/gameview/{**path}`  | any + WebSocket | Reverse proxy to `IEngine.GameView.Upstream`                    |
| `/healthz`            | GET             | Liveness probe for local checks                                 |

### 6.2 `/api/config`

```json
{
    "version": 1,
    "agent": {
        "id": "claude-code",
        "name": "Claude Code",
        "capabilities": ["interrupt", "resume"]
    },
    "engine": { "id": "unity", "name": "Unity" },
    "actions": [
        { "id": "play", "label": "Play", "kind": "play" },
        { "id": "stop", "label": "Stop", "kind": "stop" },
        { "id": "recompile", "label": "Recompile", "kind": "recompile" }
    ],
    "gameView": { "path": "/gameview/receiver/index.html" }
}
```

### 6.3 WebSocket frames

Server to client, one envelope per text frame:

```json
{
    "sequence": 42,
    "timestamp": "2026-11-07T10:15:03.120+00:00",
    "event": {
        "type": "agent.tool.started",
        "callId": "toolu_01…",
        "tool": "Edit",
        "summary": "Assets/Scripts/Player/JumpConfig.cs",
        "input": {}
    }
}
```

Client to server:

```json
{ "type": "prompt", "text": "make the player jump 20% higher" }
{ "type": "interrupt" }
{ "type": "action", "actionId": "play" }
```

- JSON uses camelCase, enums as camelCase strings (`"working"`), and source-generated serialization only. This pattern is verified to compile and round-trip on .NET 11 (RC3) with reflection disabled, by `CanopyJsonContextTests`:

    ```csharp
    [JsonSourceGenerationOptions(
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        Converters = [typeof(CamelCaseEnumConverter<AgentState>), typeof(CamelCaseEnumConverter<EngineState>) /* … */])]
    [JsonSerializable(typeof(EventEnvelope))]
    [JsonSerializable(typeof(CanopyEvent))]
    [JsonSerializable(typeof(ClientCommand))]
    public sealed partial class CanopyJsonContext : JsonSerializerContext;   // public: the server serializes with it

    // AOT-safe: the generic converter, never the non-generic JsonStringEnumConverter.
    internal sealed class CamelCaseEnumConverter<TEnum>() : JsonStringEnumConverter<TEnum>(JsonNamingPolicy.CamelCase)
        where TEnum : struct, Enum;
    ```

- The `type` discriminator must be the **first property**. Either enforce this in the client, or set `AllowOutOfOrderMetadataProperties = true` on the server (with a test for it).
- Max inbound frame size is 64 KB; anything larger closes the socket with `1009`.
- The server sends WebSocket pings every 30 s, because Cloudflare closes idle connections after about 100 s.
- Image attachments (later milestone) go over HTTP `POST /api/attachments` and are referenced by id in the prompt, not base64 in frames.

---

## 7. Claude Code agent (`GroveGames.Canopy.Agents.ClaudeCode`)

### 7.1 Process model

One long-lived headless Claude Code process per session, started in the project folder:

```
claude -p
  --input-format stream-json
  --output-format stream-json
  --verbose
  --permission-mode <mode>
  --permission-prompts none
  [--model <model>]
  [--resume <session-id>]
  [--append-system-prompt <engine instructions>]
  [extra arguments from config]
  [--allowedTools <tool> …]          ← variadic, so always last
```

**Verified against Claude Code 2.1.317** (`claude --help` and recorded runs, 2026-11-07). Findings:

- `--permission-mode` choices are `acceptEdits`, `auto`, `bypassPermissions`, `manual`, `dontAsk` and `plan`. There is no `default` (`init` reports `"permissionMode":"default"` for `manual`).
- `--permission-prompts host|none` (default `host`) decides who answers approval prompts in `-p` mode. With `host`, a tool call that needs approval waits for the SDK host, which Canopy can't answer before M9, so the turn would stall. Canopy passes **`none`**: the call is denied, Claude gets an error `tool_result` plus a `system/permission_denied` event, and the turn continues.
- `--system-prompt-snapshot` defaults to `on`: the appended system prompt is recorded on the first request and reused on resume, so changed engine instructions only reach new sessions.
- The agent loads the user's global Claude Code setup: plugins, skills, output style and **claude.ai MCP connectors** (for example Gmail). See Q12.
- Each prompt is written to stdin as one JSON line: `{"type":"user","message":{"role":"user","content":[{"type":"text","text":"…"}]}}`.
- stdout gives one JSON event per line, which is parsed and mapped (§7.2). stderr lines go to `LogEmitted(Information)` (source `claude-code`).
- **Re-verify on every Claude Code upgrade.** Flags evolve, and the parser ignores unknown event types and fields.

### 7.2 Event mapping

| Claude stream-json (2.1.317)                                                       | Canopy event                                                                                                                                                                                                                                                                             |
| ---------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `system/init` (`session_id`, `model`)                                              | `AgentSessionStarted`, **only when the session id changes**: `init` is repeated at the start of every turn                                                                                                                                                                               |
| `assistant` → content `text`                                                       | `AgentMessage`                                                                                                                                                                                                                                                                           |
| `assistant` → content `tool_use` (`id`, `name`, `input`)                           | `AgentToolStarted`. Summary from the first of `command`, `file_path`, `notebook_path`, `path`, `pattern`, `url`, `query`, `description`, `prompt`; paths under the project are made relative; first line, at most 120 chars. Inputs over `MaxEventBytes` become `{"omitted":true}`       |
| `user` → content `tool_result` (`tool_use_id`, `content`, `is_error`)              | `AgentToolCompleted` (content is a string or blocks; text blocks joined, images shown as `[image]`)                                                                                                                                                                                      |
| `system/permission_denied` (`tool_name`)                                           | `LogEmitted(Warning)`: the tool needs approval, which the phone can't give yet                                                                                                                                                                                                           |
| `rate_limit_event` (`status`, `utilization`, `rateLimitType`, `resetsAt`)          | `allowed_warning` → `LogEmitted(Warning)` ("usage is at 90% of the weekly limit"); `rejected` → `LogEmitted(Error)` with the reset time; repeats suppressed                                                                                                                              |
| `result` (`is_error`, `duration_ms`, `num_turns`, `total_cost_usd`)                | `AgentTurnCompleted`, then `AgentStateChanged(Idle)`. `total_cost_usd` is **cumulative per session** (also across `--resume`), so the event carries the per-turn difference, or null when the baseline is unknown (the first turn after resuming a session from an earlier `canopy` run) |
| `control_response`, `system/task_summary`, `system/post_turn_summary`, `user` text | ignored                                                                                                                                                                                                                                                                                  |
| anything else, non-JSON                                                            | ignored (non-JSON logged at Debug)                                                                                                                                                                                                                                                       |

Outputs and messages over `Canopy:History:MaxEventBytes` are truncated on a UTF-8 boundary with a `… [truncated, N more bytes]` marker.

`ClaudeStreamParser.Parse(ReadOnlySpan<byte> line, ICollection<CanopyEvent> output)` is **not a pure function**, as originally planned. One parser follows one agent across process restarts, because the deduplication and the cost difference above depend on earlier lines. It has no I/O, so it's tested by feeding the recorded transcripts in `tests/GroveGames.Canopy.Agents.ClaudeCode.Tests/Fixtures/*.jsonl` (see the README there for the version and the sanitization).

### 7.3 Lifecycle

- **Start:** spawn the process and set state to `Starting`, then `Idle` once the process is up. A configuration that skips permission checks is logged and published as a warning.
- **Prompt:** publish `PromptSubmitted`, write the line, and set state to `Working`. A prompt sent while a turn runs is queued by the agent (up to 16, then rejected with a warning) and written when the turn's `result` arrives, so state stays `Working`.
- **Turn end:** on the `result` event, set state to `Idle`.
- **Interrupt:** graceful (Q2, resolved). Write `{"type":"control_request","request_id":"canopy-interrupt-N","request":{"subtype":"interrupt"}}`. Claude Code answers with `control_response/success`, rejects the running tool, and ends the turn with `result/error_during_execution` (`is_error: true`). Waiting prompts are dropped. If no `result` arrives within `InterruptTimeoutSeconds`, the process tree is killed and the next prompt restarts it with `--resume`.
- **Crash:** when the process exits unexpectedly, close an open turn with `AgentTurnCompleted(IsError: true)`, publish `LogEmitted` (Error during a turn, Warning when idle), set state to `Stopped`, and restart lazily on the next prompt with `--resume <session id>`. The fixtures don't show whether the process survives an interrupt for the next prompt; both cases end up in a working state.

### 7.4 Options (`Canopy:Agents:ClaudeCode`)

```json
{
    "ExecutablePath": "claude",
    "PermissionMode": "acceptEdits",
    "AllowedTools": [
        "Bash(unity:*)",
        "Bash(dotnet:*)",
        "Bash(git status)",
        "Bash(git diff:*)"
    ],
    "Model": null,
    "ExtraArguments": [],
    "PermissionPrompts": "none",
    "InterruptTimeoutSeconds": 10
}
```

Permissions are usually configured more completely in the project's own `.claude/settings.json`, which Claude Code also reads. Canopy's options are for what is specific to remote use. The code defaults `AllowedTools` to empty: the configuration binder appends to a list that already has items, so the example list belongs in `appsettings.json` (M4), not in the options constructor. `PermissionMode` and `PermissionPrompts` are validated against the values above; `bypassPermissions` and `--dangerously-skip-permissions` in `ExtraArguments` are allowed but logged loudly at startup and published to the phone.

### 7.5 Permission prompts (later milestone)

v1 relies on permission mode and allowlists, because nobody is at the machine to answer prompts. Later, Canopy surfaces approvals on the phone:

- New events: `AgentPermissionRequested(RequestId, Tool, Summary, Input)` and `AgentPermissionResolved(RequestId, Allowed)`.
- New command: `{"type":"permission","requestId":"…","allow":true}`.
- Claude Code implementation: `--permission-prompt-tool` pointing at a small MCP tool that `canopy` serves, which blocks until the phone answers (with a timeout that denies). Verify the mechanism on the current Claude Code version first. As of 2.1.317 `--permission-prompt-tool` is **not** listed in `--help`. `--permission-prompts host` says the SDK host answers, and stream-json already carries `control_request`/`control_response`, so the host-side control protocol is the likely mechanism now. Record a fixture of a `host` prompt before designing M9.
- Exposed through `AgentCapabilities.PermissionPrompts`, so other agents can opt in.

---

## 8. Unity engine (`GroveGames.Canopy.Engines.Unity` + `com.grovegames.canopy`)

### 8.1 Driving the Editor

Through the Unity CLI (`unity`) and the project's Pipeline package (`com.unity.pipeline`, Unity 6.0+). Every call passes `--project-path <project>`, `--no-banner`, and `--format json` where parsing is needed, with `UNITY_NO_AGENT_HINTS=1` set in the environment.

| Action      | Kind      | Command (verify with `unity command --query <term>`) |
| ----------- | --------- | ---------------------------------------------------- |
| `play`      | Play      | `unity command editor.playmode start`                |
| `stop`      | Stop      | to be discovered (`--query playmode`)                |
| `pause`     | Pause     | to be discovered                                     |
| `recompile` | Recompile | `unity recompile`                                    |
| `refresh`   | Refresh   | to be discovered (asset database refresh)            |

Actions come from configuration (`Canopy:Engines:Unity:Actions`), with the table above as defaults. Users can add custom actions that map to any `unity …` arguments, such as running a specific `[CliCommand]` from their own project.

### 8.2 Status

- Poll `unity status --project-path <p> --format json` every `StatusPollSeconds` (default 3 s) while at least one client is connected.
- Map the result to `EngineState`: no instance → `Unavailable`, importing or loading → `Loading`, compiling → `Compiling`, Safe Mode → `Error` (with the compile errors as detail, which are actionable to send to the agent), ready → `Ready`, plus Play Mode state if it is exposed.
- Publish `EngineStateChanged` only on change.
- Branch on exit codes and `errors[0].code`, never on human text. Exit codes: `12` means no Editor answered, `17` busy (loading, compiling, Safe Mode), `18` blocked by a modal dialog.

### 8.3 Agent instructions (contributed to Claude)

Approximately:

> This is a Unity project and a Unity Editor may be running for it. Drive the Editor with the `unity` CLI, and always pass `--project-path <path>`. Run `unity status` before editing scenes, prefabs, or assets; when an Editor is reachable, change them through `unity command` instead of hand-editing `.unity`, `.prefab`, or `.asset` YAML. After changing C#, run `unity recompile` and fix any errors before reporting done. The user is watching the Game View on a phone: say when it's worth pressing Play.

Setup can also run `unity setup claude` (or `unity skill install claude-code`), so Claude Code gets Unity's own agent skills. Document this in the README rather than doing it silently.

### 8.4 Game view

v1 uses **Unity Render Streaming** (`com.unity.renderstreaming`):

- **In the Editor:** the `com.grovegames.canopy` package spawns a streaming rig on every `EnteredPlayMode`, so no scene contains it:
    - `SignalingManager` (WebSocket signaling at `ws://127.0.0.1:<port>`)
    - `Broadcast`
    - `VideoStreamSender` with **Source = Screen**, because Camera misses Screen Space Overlay UI
    - `InputReceiver`, so touch reaches the game
- **Signaling and receiver page:** the Render Streaming WebApp runs as a sidecar. `UnityEngine.StartAsync` launches it if `WebAppPath` is configured, and `GameView.Upstream` points at it.
- **Proxy:** the phone loads `/gameview/receiver/index.html` from the same origin as Canopy. The proxy rewrites paths, forwards HTTP, and bridges WebSockets for signaling.
- **Later milestone (§12, M8):** replace the WebApp with signaling built into `canopy` and a Canopy-owned receiver. That drops the Node sidecar, removes the iframe, and lets the client inject TURN credentials (§9.3).

### 8.5 UPM package `com.grovegames.canopy`

Editor-only, under `src/GroveGames.Canopy.Unity/Packages/com.grovegames.canopy/`:

- `Editor/CanopyPlayModeBootstrap.cs`: `[InitializeOnLoad]` that subscribes to `playModeStateChanged` and instantiates the rig with `DontDestroyOnLoad`.
- `Editor/CanopyRigBuilder.cs`: a menu item, _Tools > Canopy > Create Streaming Rig_, that builds and saves the rig prefab, so setup isn't manual.
- `Editor/CanopySettings.cs` plus a settings provider under _Project Settings > Canopy_: enabled, signaling URL, stream resolution, fps, and bitrate. Follows the house settings pattern (ScriptableObject in `Assets/Settings/`, `EditorBuildSettings` config object, UI Toolkit provider, no singletons).
- A per-machine toggle in `EditorPrefs` (_Tools > Canopy > Stream Play Mode_).
- It sets `Application.runInBackground = true` in Play Mode and warns once if the Editor's _Interaction Mode_ is throttled.
- Follows the house engine-code rules: no thrown exceptions, `Debug.LogError` with fallbacks.

---

## 9. Networking and security

### 9.1 Exposure

- Kestrel binds to **loopback only** (`127.0.0.1:5080`). The phone never connects directly.
- **Cloudflare Tunnel** (`cloudflared`) maps `https://canopy.<domain>` to `http://127.0.0.1:5080`. WebSockets are supported, and no inbound ports are opened.
- **Cloudflare Access** application on that hostname, with a policy allowing only the owner's identity. **This is required.** The README and `canopy doctor` (later) must say so.

### 9.2 Defense in depth (in `canopy` itself)

- Validate the `Cf-Access-Jwt-Assertion` header on every request when `Canopy:Security:CloudflareAccess` is configured (team domain plus audience tag). Check the RS256 signature against the team's published certs, with `System.Security.Cryptography` only, no reflection-heavy JWT library. Requests without a valid token get `403`. Loopback requests may be allowed in Development.
- **Origin check** on WebSocket upgrades: `Origin` must equal the request host.
- No secrets ever reach the client. TURN credentials are short-lived and minted per session (§9.3).
- The agent never runs with a skip-all-permissions mode by default. Config validation warns loudly if one is set.

### 9.3 TURN

On mobile data (carrier NAT), WebRTC usually needs a relay. Canopy uses **Cloudflare Realtime TURN**:

- `canopy` holds the TURN key id and API token (config or environment), and exposes `GET /api/ice`, returning short-lived ICE servers generated through Cloudflare's TURN credentials API.
- The phone uses them. Unity can stay on STUN, because a relay on one side is enough when the Editor can reach Cloudflare over outbound UDP.
- v1 with the stock receiver page: ICE servers are configured statically in the WebApp config. Dynamic credentials need the Canopy-owned receiver (M8).

### 9.4 Threat notes

| Threat                                                                     | Mitigation                                                                  |
| -------------------------------------------------------------------------- | --------------------------------------------------------------------------- |
| Someone finds the hostname                                                 | Access login, plus JWT validation in `canopy`                               |
| A malicious site drives the socket through the owner's Access cookie       | Origin check, and `SameSite` cookies (Cloudflare default)                   |
| A prompt injection in project files makes the agent run dangerous commands | Permission allowlist and no skip-permissions; later, phone approvals (§7.5) |
| A leaked TURN credential                                                   | Short TTL, minted per session                                               |

---

## 10. Configuration

`appsettings.json`, which can be overridden by `appsettings.Local.json` (git-ignored), by environment variables (`CANOPY__…`), and by command-line arguments.

```jsonc
{
    "Urls": "http://127.0.0.1:5080",
    "Canopy": {
        "Workspace": {
            "ProjectPath": "/Users/onur/Documents/Repositories/GroveGames/PicnicBusters.Client",
        },
        "Agent": "claude-code",
        "Engine": "unity",
        "History": { "Capacity": 1000, "MaxEventBytes": 16384 },
        "Security": {
            "CloudflareAccess": {
                "TeamDomain": "grovegames.cloudflareaccess.com",
                "Audience": "<aud-tag>",
            },
        },
        "Turn": {
            "Provider": "cloudflare",
            "KeyId": "<key-id>",
            "ApiTokenEnv": "CANOPY_TURN_TOKEN",
            "TtlSeconds": 3600,
        },
        "Agents": {
            "ClaudeCode": {
                "ExecutablePath": "claude",
                "PermissionMode": "acceptEdits",
                "AllowedTools": [],
                "ExtraArguments": [],
            },
        },
        "Engines": {
            "Unity": {
                "CliPath": "unity",
                "StatusPollSeconds": 3,
                "CommandTimeoutSeconds": 120,
                "WebAppPath": null,
                "WebAppPort": 8080,
                "ReceiverPath": "/receiver/index.html",
                "Actions": [
                    {
                        "Id": "play",
                        "Label": "Play",
                        "Kind": "play",
                        "Arguments": ["command", "editor.playmode", "start"],
                    },
                    {
                        "Id": "recompile",
                        "Label": "Recompile",
                        "Kind": "recompile",
                        "Arguments": ["recompile"],
                    },
                ],
            },
        },
    },
}
```

- Options are bound with the configuration binding source generator and validated at startup (`ValidateOnStart`, source-generated validators). A bad config fails fast with a clear message.
- Later: `canopy init` writes a local config interactively, with the project path, agent, and engine picked from the registered providers.

---

## 11. Extensibility

### 11.1 Registration model

Providers are **compiled in and registered explicitly**. Native AOT can't load assemblies at runtime, and explicit registration keeps trimming safe.

```csharp
// GroveGames.Canopy.Server/Program.cs
builder.Services
    .AddCanopy(builder.Configuration.GetSection("Canopy"))
    .AddClaudeCodeAgent()   // from GroveGames.Canopy.Agents.ClaudeCode
    .AddUnityEngine();      // from GroveGames.Canopy.Engines.Unity
```

- `AddCanopy` returns an `ICanopyBuilder` (services plus the configuration section).
- Each provider package exposes one `Add…` extension on `ICanopyBuilder`, which binds its own options section and registers its `IAgentProvider` or `IEngineProvider`.
- At startup the session resolves `IEnumerable<IAgentProvider>` and `IEnumerable<IEngineProvider>` and picks by `Canopy:Agent` and `Canopy:Engine`. If the id is unknown, startup fails and lists the registered ids.

### 11.2 Adding an agent (checklist)

1. Create `src/GroveGames.Canopy.Agents.<Name>` referencing only the core, plus a matching tests project.
2. Implement `IAgentProvider` and `IAgent`. Map native output to the events in §5.3. Declare honest `AgentCapabilities`.
3. Add `<Name>AgentOptions`, `Add<Name>Agent(this ICanopyBuilder)`, and an options section under `Canopy:Agents:<Name>`.
4. Record fixture transcripts and test the parser plus lifecycle with an `IProcessHost` test double.
5. Register it in `Program.cs`, document it in the README, and add it to the slnx.

No change to the core, the protocol, or the phone client should be needed. **If one is, the abstraction is wrong**: fix the core in a separate PR first.

### 11.3 Adding an engine (checklist)

Same shape: `src/GroveGames.Canopy.Engines.<Name>`, implementing `IEngineProvider` and `IEngine` (actions, status, game view, agent instructions), plus any in-engine package as `src/GroveGames.Canopy.<Name>/`.

### 11.4 Likely next providers (to keep the design honest)

- **Agents:** Codex CLI (`codex exec --json`), Gemini CLI. Both are CLI and JSON streaming, so they fit `IProcessHost`.
- **Engines:** Godot (an editor plugin with a WebRTC streaming addon), and a custom .NET game or test runner (no game view, actions only).

Review the abstractions against at least one of these on paper before M2 is done.

---

## 12. Implementation plan

Each milestone ends green: build, tests, and format pass, and the server's AOT publish produces **zero** trim or AOT warnings.

| #   | Milestone         | Scope                                                                                                                                                        | Done when                                                                                                                              |
| --- | ----------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------- |
| M0  | Skeleton          | `Canopy.slnx`, all projects from §4 (empty), test projects, CI workflows (`tests.yml`, `format.yml` via `grovegs/workflows`)                                 | `dotnet build`, `dotnet test`, and `dotnet publish src/GroveGames.Canopy.Server -c Release -r osx-arm64` all succeed                   |
| M1  | Core              | Abstractions (§5), events and commands with a `JsonSerializerContext`, `EventHub`, `CanopySession`, `ICommandRunner`, `IProcessHost`, options and validation | Unit tests cover the hub (replay after seq, truncation, slow subscriber), round-tripping every event and command, and session dispatch |
| M2  | Claude Code agent | Argument builder, stream parser, lifecycle, resume, interrupt, instructions                                                                                  | Parser fixture tests; lifecycle tests with a test `IProcessHost`; a manual run against real `claude` in a sample project               |
| M3  | Unity engine      | Actions, status polling and mapping, instructions, WebApp sidecar                                                                                            | Tests with a test `ICommandRunner` (exit codes 0/12/17/18, JSON parsing); a manual Play/Stop against a real Editor                     |
| M4  | Server            | `/api/config`, `/api/ws`, `/gameview` proxy, embedded static files, origin check, `/healthz`                                                                 | Integration tests with `TestServer` (WebSocket replay after seq, command dispatch, origin rejection); AOT binary runs locally          |
| M5  | Phone client      | Neutral protocol, layouts, action buttons from config, engine status chip, reconnect with `after`, PWA, Wake Lock                                            | Primary scenario (§2) works on Wi-Fi                                                                                                   |
| M6  | Unity package     | Bootstrap, rig builder menu, settings provider, docs                                                                                                         | Fresh project: install package, create rig, press Play, stream visible on the phone                                                    |
| M7  | Remote access     | Cloudflare Tunnel and Access docs, JWT validation, `/api/ice`, TURN in WebApp config                                                                         | Primary scenario works on **mobile data**; a request without Access JWT gets 403                                                       |
| M8  | Own receiver      | Signaling in `canopy`, Canopy receiver page with injected ICE, no WebApp sidecar, no iframe                                                                  | M7 scenario without the Node sidecar                                                                                                   |
| M9  | Interaction       | Phone permission approvals (§7.5), image prompts (frame from the game view), `canopy init`, `canopy doctor`                                                  | —                                                                                                                                      |
| M10 | Second provider   | One of §11.4                                                                                                                                                 | Added without touching the core or the client                                                                                          |

---

## 13. Decisions

| Decision                   | Chosen                                                                                                                                                                           | Rejected and why                                                                                                                                                                                                       |
| -------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Host language              | .NET 11, Native AOT                                                                                                                                                              | Rust: no measurable benefit for a relay; AOT already gives a single small binary, and the team knows .NET.                                                                                                             |
| Control transport          | Plain WebSocket and JSON                                                                                                                                                         | SignalR: heavier and more AOT friction for one client. gRPC: browsers only get gRPC-Web, with no bidirectional streaming.                                                                                              |
| Agent integration          | Claude Code CLI in headless stream-json mode                                                                                                                                     | Agent SDK: TypeScript and Python only, and usually API-key billing. The raw API: would reimplement the agent loop and tools.                                                                                           |
| Engine integration (Unity) | Unity CLI and Pipeline package                                                                                                                                                   | Unity MCP server: deprecated in favour of the CLI; the CLI covers more.                                                                                                                                                |
| Game view                  | WebRTC (Unity Render Streaming)                                                                                                                                                  | Screenshots: not live. Moonlight/Parsec: separate app, whole desktop, needs UDP and Tailscale. Unity Remote: USB only.                                                                                                 |
| Remote access              | Cloudflare Tunnel, Access, and TURN                                                                                                                                              | Tailscale: needs an app on the phone; fine as an alternative and to be documented.                                                                                                                                     |
| Same-origin game view      | Proxy under `/gameview`                                                                                                                                                          | Separate hostname: a second Access login, and third-party-cookie issues in iframes on iOS.                                                                                                                             |
| Providers                  | Compiled in, explicit registration                                                                                                                                               | Runtime plugin loading: incompatible with Native AOT.                                                                                                                                                                  |
| Phone client               | PWA served by `canopy`. If device testing shows a real need (reliable alerts, Live Activities, App Store distribution), add a thin `WKWebView` shell around the same web client. | Full SwiftUI client: a second client to keep in sync with the protocol. `net11.0-ios` with UIKit: needs native WebRTC bindings. .NET MAUI: an extra abstraction layer with little benefit for a video view and a chat. |
| Mac host UI                | Headless `canopy` with no Mac app                                                                                                                                                | Menu bar app: only a convenience for start/stop and status; can be added later without affecting the core.                                                                                                             |

---

## 14. Testing strategy

- **xUnit v3**, no mocking frameworks; test doubles are private sealed nested classes prefixed `Test`, per house rules.
- **Test runner:** the `xunit.v3.mtp-off` package, which runs through VSTest. The default `xunit.v3` 4.x package uses Microsoft Testing Platform, which .NET 10 and later SDKs only run through `dotnet test --project`, while the shared `grovegs/actions` test action passes the project path positionally.
- **Core:** pure unit tests. `TimeProvider` is injected, and the hub is tested with deterministic sequences.
- **Providers:** parsers tested against fixtures recorded from real tools, and lifecycles tested with `IProcessHost` and `ICommandRunner` test doubles. Fixtures are re-recorded when tool versions change, and noted in the fixture header.
- **Server:** `TestServer` integration tests over real WebSockets. A dedicated test publishes with AOT in CI (or at least runs `dotnet publish` with `-warnaserror` for IL2xxx/IL3xxx).
- **Client:** a manual checklist in `docs/` for M5 (iOS Safari, Android Chrome, PWA standalone, lock and unlock reconnect, rotation). Automated tests later, with Playwright mobile emulation.
- **End-to-end:** the primary scenario (§2), run manually per release.

---

## 15. Risks and open questions

| #   | Question or risk                                                                                                                                              | Plan                                                                                                                                                       |
| --- | ------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Q1  | Does driving `claude -p` from a personal server stay within the Claude plan terms, and how is usage billed?                                                   | Check current Anthropic terms before any public release.                                                                                                   |
| Q2  | Does stream-json input support a graceful interrupt control message?                                                                                          | **Resolved (2.1.317):** yes, `control_request` with `subtype: interrupt`. See §7.3; killing is the fallback.                                               |
| Q3  | Exact Unity CLI command names for stop, pause, refresh, and the Play Mode state in `unity status`                                                             | Discover with `unity command --query` on Unity 6 and record them in §8.1.                                                                                  |
| Q4  | An unfocused or occluded Unity Editor on macOS throttles (Interaction Mode, App Nap), so the stream freezes                                                   | Document No Throttling; investigate disabling App Nap for Unity; warn from the package.                                                                    |
| Q5  | Render Streaming hardware encoding on Apple Silicon in the Editor                                                                                             | Verify early in M6; fall back to software VP8 at lower resolution.                                                                                         |
| Q6  | Render Streaming WebApp signaling path and flags vary by version                                                                                              | Pin a version in docs; M8 removes the dependency.                                                                                                          |
| Q7  | Polymorphic JSON discriminator ordering from the browser                                                                                                      | Client always writes `type` first; server test with `AllowOutOfOrderMetadataProperties`.                                                                   |
| Q8  | A phone in game-only layout while the agent asks something                                                                                                    | Badge on the layout toggle for unseen agent messages.                                                                                                      |
| Q9  | Product name collisions for "Canopy"                                                                                                                          | Check trademarks and the npm/NuGet/UPM namespaces before the public launch.                                                                                |
| Q10 | iOS PWA limits are untested for Canopy: Wake Lock and keyboard behaviour in Home Screen mode, web push reliability, and the Access login in standalone mode   | Verify on a real iPhone in M5, record the results here, and use them to decide whether the native shell (§13) is needed.                                   |
| Q11 | If the native shell is built, identity providers such as Google may block sign-in inside a `WKWebView`                                                        | Run the Cloudflare Access login through `ASWebAuthenticationSession`, and verify it with the configured provider.                                          |
| Q12 | The phone-driven agent inherits the user's global Claude Code setup, including claude.ai MCP connectors such as Gmail, so a prompt injection could reach them | Decide before M7 (remote access): consider defaulting `ExtraArguments` to `--strict-mcp-config` and/or `--setting-sources project,local`, and document it. |

---

## 16. Glossary

- **Agent:** a coding assistant process that edits the project (Claude Code in v1).
- **Engine:** the game engine and editor being driven (Unity in v1).
- **Provider:** a compiled-in adapter that creates agents or engines.
- **Session:** one agent and one engine for one project, shared by every connected device.
- **Game view:** the live stream of the running game.
- **Sidecar:** a helper process started by an engine provider (for example the Render Streaming WebApp).
