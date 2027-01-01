# CLAUDE.md

GroveGames.Canopy is a native desktop app for developing a game: the running game on the left, a chat with a CLI agent on the right (Claude, or Codex, Gemini and Grok over ACP). The mobile apps are the same interface, connected to the desktop app. Unity, Godot and HTML games work, GroveEngine is next.

**Read `docs/design.md` before any change.** It is the source of truth for architecture, naming, protocol and milestones. If an implementation needs to deviate from it, update the design doc in the same change and say why.

## Commands

```bash
dotnet build
dotnet format
dotnet test
src/GroveGames.Canopy.Desktop/MacOS/bundle.sh                       # Native AOT build of Canopy.app
VERSION=1.2.3 src/GroveGames.Canopy.Desktop/MacOS/dmg.sh installers # macOS installer
npx prettier --write "**/*.{json,md}"
```

`main` takes squash pull requests only, and the `Checks Passed` check must be green. Pull request titles follow Conventional Commits.

Canopy is an application, not a package, so it has its own checks and release (`docs/design.md` §14). Pull requests build the real installers with Native AOT. Releases are started by hand from the Release workflow.

## Working on milestones

- Work milestone by milestone (`docs/design.md` §11), in order. Restate the scope and "done when" first, then implement, then verify against them.
- Each milestone ends with build, tests and format green. The Native AOT publish must produce no IL2xxx/IL3xxx warnings.
- Check anything uncertain (CLI flags, Unity behaviour, platform APIs) against the real tool before code depends on it, and record it in the design doc.
- `spikes/` holds throwaway experiments and `archive/` the earlier phone PWA. Read them, borrow from them, never reference them from `src/`. The rules below do not apply there.

## Language

Everything in the repository and the app is English: UI text, code, docs, commits.

## Architecture rules

- `Host` never references Avalonia. `App` is the interface of every device and never references `Server` or `Desktop`.
- The iOS and Android projects are not in `Canopy.slnx`, because they need workloads. Build them after a change in `App` (`docs/design.md` §8).
- Add a project only when something forces a boundary, and an interface only for a second implementation or a test that cannot use the real thing. `docs/design.md` §4 lists what is planned and why.
- Mobile connects to the desktop app, never to an engine.
- Each tab is one project folder with its own agent, engine, game and conversation. The folder is a git worktree on its own branch under `~/.canopy/worktrees`, or the project itself when it has no git.
- Canopy opens and closes a tab's engine through `IEngine`, and never closes one it did not open. No Play or Recompile buttons: the agent does that through the engine's CLI, and the user with a command such as `/play`.
- What needs no intelligence does not go to the agent. It becomes automatic or one of `IEngine.Commands`, so it costs no tokens.
- What an engine needs to ask is an `EngineResult.Question`, shown in the tab. Never accept for the user anything that changes or discards their files.
- Only `Engines/<Name>/` in Host names an engine. The rest works with any that speaks the frame protocol.
- Never delete anything that may hold work the user has not saved elsewhere, such as a scene backup, unless they chose Delete. The folder of a closed tab goes only after git has recorded all of its work.
- The agent is a CLI the user installed, unmodified, behind `IAgent`. The chat shows the conversation and permission requests, never logs or tool output.
- Canopy never sees or stores agent credentials, and never skips permissions.
- No plugin loading, no assembly scanning.
- Run CLIs with an argument list, never a joined string.
- No IDE features: no code editor, file tree or inspector.

## Security rules

- No remote access without authentication, not even on the local network. Nothing listens until the user turns remote access on.
- Whoever controls the agent controls the machine. Treat every remote message as untrusted input.
- No secrets in committed files.

## Native AOT rules

- Every project targets `net11.0` with `IsAotCompatible=true`; the apps publish with Native AOT.
- No reflection-based serialization, no reflection-heavy libraries, no `dynamic`, no runtime generic instantiation.
- Options are bound with the configuration binding generator and validated with a source-generated validator and `ValidateOnStart`.
- Native interop uses `LibraryImport`, not `DllImport`. The Unity package is the exception.
- Avalonia bindings are compiled bindings.

## Structure

- `src/` holds the projects, `tests/GroveGames.Canopy.<Name>.Tests` their tests, and `sandbox/` the apps that try them out: `UnityApplication` for the Unity package, `HtmlGame` for the game view without an engine, `DotnetBenchmark` for BenchmarkDotNet.
- One top-level type per file, named after the type, in tests and sandboxes too.
- Files sit at the project root. Add a folder only for a real group, and give it the matching namespace (`Agents/` is `GroveGames.Canopy.Host.Agents`).
- What `netstandard2.1` lacks goes in `Polyfills/<Namespace>/`.

## Code rules

- Modern C# is welcome: file-scoped namespaces, `var`, pattern matching, collection expressions, `Lock`. The Unity package is limited to C# 10 and uses block namespaces.
- **No primary constructors**, on any type, which also rules out positional records.
- A class or struct keeps its state in private fields named `_camelCase`, `readonly` when they do not change. Static fields are `s_camelCase`.
- Order: constants, fields, properties, constructors, public methods, private methods.
- Expose a field with an expression-bodied getter, `public int Length => _length;`, instead of an auto-property. Options classes, which the configuration binder must set, and Avalonia properties are the exceptions.
- Assign fields in constructor bodies, not in declarations (constants and static readonly values excepted).
- Small data types are a `readonly struct` built the same way: private readonly fields, getters and a constructor.
- Methods have block bodies. Validation comes first, followed by an empty line.
- Interface members have no accessibility modifier.
- Seal classes. Public APIs are interfaces first.
- Validate with `ArgumentNullException.ThrowIfNull`, `ArgumentOutOfRangeException.ThrowIf…` and `ObjectDisposedException.ThrowIf`.
- Thread-safe classes use `volatile int _disposed` with `Interlocked`; single-threaded classes use `bool _disposed`. Use `volatile` and `Interlocked` only when access is really concurrent.
- Use `TimeProvider`, never `DateTime.UtcNow` or a bare `Task.Delay`.
- Every async API takes a `CancellationToken`.
- No comments, no XML documentation, no regions, in code, scripts and workflows alike. The only exception is truly low-level work that the code cannot show, such as who frees native memory or a byte layout. A reason worth keeping goes in `docs/design.md`.

## Performance rules

- Aim for zero allocation on every repeated path: frames, input and network messages. Allocate at start-up and reuse.
- Use `Span<T>`, `stackalloc` (under 1 KB) and `ArrayPool<T>`. Write to `IBufferWriter<byte>` instead of returning arrays.
- No LINQ, closures, boxing or string formatting on those paths.
- Prefer `ValueTask` when a result is often ready synchronously.
- `FrozenDictionary` and `FrozenSet` for lookups that do not change, `ImmutableArray` for immutable lists.
- Every queue is bounded. A slow video consumer skips frames, a slow chat client is disconnected, and neither ever blocks the engine or the UI.
- A path that must not allocate has a test that checks `GC.GetAllocatedBytesForCurrentThread()` around many calls. Speed is measured in `sandbox/DotnetBenchmark`.

## Testing rules

- xUnit v3, no mocking frameworks.
- Test doubles are private sealed nested classes with a `Test` prefix, for example `TestOutput`. Each test file is self-contained.
- Test files mirror source files with a `Tests` suffix. Methods are named `Method_Condition_Expected`, in AAA layout.
- Time is a test `TimeProvider`; nothing waits for the real clock.
- Parsers of external output are tested with recordings of the real tool, with its version noted in `docs/design.md`.
- UI behaviour is tested with Avalonia's headless platform through `HeadlessApplication`, because `Avalonia.Headless.XUnit` does not support xUnit 4. Anything it cannot cover, such as native key input, needs a check in a real window.

## Unity package rules (`com.grovegames.canopy`)

- In `src/GroveGames.Canopy.Unity/Packages/com.grovegames.canopy`. Editor-only, and only what needs Unity: sharing frames, receiving input, hiding the Editor.
- Never throw: use `Debug.LogError`, `Debug.LogWarning` or `Debug.Assert` and fall back.
- Settings are a ScriptableObject in `Assets/Settings/`, registered with `EditorBuildSettings.AddConfigObject()`, shown in Project Settings with UI Toolkit and read through `GetOrCreate()`. No singletons, no `Resources.Load()`. Per-machine toggles go in `EditorPrefs`.
- Projects that use the package need `Assets/csc.rsp` with `-langversion:10` and `-nullable:enable`.
- Every file and folder has a `.meta`.
- A crash in the native plugin takes the Editor down. Try plugin changes in batch mode first.
