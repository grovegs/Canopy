<img src="icon/canopy.svg" width="96" alt="" />

# Canopy

A native desktop app for developing a game: the running game on the left, a chat with your AI agent on the right.

- **Live game view:** the engine's picture through a shared GPU texture, with clicks going back into the game. The engine's editor stays hidden.
- **Agent chat:** sign in to Claude and ask for changes. No logs, only the conversation and what needs your permission. More CLI agents will follow.
- **Tabs:** each tab has its own project, agent and engine. Work on several games at once, or twice on the same one in separate git worktrees.
- **No engine buttons:** Canopy opens and closes the engine with its tab, and the agent runs, stops and recompiles the game.
- **Other computers:** open the tabs of your Mac on another computer, with its games and conversations. Off until you turn it on.
- **Mobile:** the same interface, connected to the desktop app. Works in the simulators, not in any store yet.

Unity, Godot and HTML games come first, GroveEngine next. Built with .NET and [Avalonia](https://avaloniaui.net).

> Status: early. The desktop app has a working chat with Claude and shows a running Unity, Godot or HTML game on macOS. On Windows and Linux it shows HTML games. See [docs/design.md](docs/design.md).

## Run

```bash
dotnet run --project src/GroveGames.Canopy.Desktop -- /path/to/project
```

`src/GroveGames.Canopy.Desktop/MacOS/bundle.sh` builds `Canopy.app` with Native AOT. The Release workflow builds the installers: a `.dmg` for macOS, a setup program for Windows, and a `.deb` and an archive for Linux.

## Repository

| Path                                    | What                                                |
| --------------------------------------- | --------------------------------------------------- |
| `docs/design.md`                        | Design document                                     |
| `src/GroveGames.Canopy.Host`            | Agents and the game link, without any UI            |
| `src/GroveGames.Canopy.Server`          | Lets other devices in                               |
| `src/GroveGames.Canopy.App`             | The interface, shared by all apps                   |
| `src/GroveGames.Canopy.Desktop`         | The desktop app                                     |
| `src/GroveGames.Canopy.iOS`, `.Android` | The mobile apps, built on their own (design doc §8) |
| `src/GroveGames.Canopy.Unity`           | Unity package `com.grovegames.canopy`               |
| `spikes/`                               | Throwaway experiments and their results             |
| `archive/`                              | The earlier phone PWA direction, for reference only |

## License

MIT © Grove Games
