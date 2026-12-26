# Archive

Kept for reference. Nothing here is built, tested or referenced.

## v0.1

The phone PWA direction, replaced on 2026-12-26. See the [old design](../docs/archive/design-v0.1-pwa.md).

| Project                               | What it was                                                    | Worth reusing                                                  |
| ------------------------------------- | -------------------------------------------------------------- | -------------------------------------------------------------- |
| `GroveGames.Canopy.Agents.ClaudeCode` | Claude Code over stream-json, with recorded fixtures and tests | Findings about the CLI; process restart and interrupt handling |
| `GroveGames.Canopy.Server`            | ASP.NET Core host, only a skeleton                             | Nothing                                                        |
| `GroveGames.Canopy`                   | Core: engine abstraction, event hub, process helpers           | `EventHub`'s replay logic for mobile (N3)                      |
| `GroveGames.Canopy.Engines.Unity`     | Empty project                                                  | Nothing                                                        |

Everything from v0.1 is here, so its project references still work.

## Terminal

The terminal pane of the desktop app and its tests, replaced by the agent chat on 2026-12-26. It worked: `TerminalSession` over `Porta.Pty`, and a pane over `SvcSystems.UI.Terminal`.
