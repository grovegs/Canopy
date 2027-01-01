# Contributing to Canopy

Thank you for helping. This page says what fits Canopy, how to build it, and what a pull request needs. By taking part you agree to our [code of conduct](https://github.com/grovegs/.github/blob/main/CODE_OF_CONDUCT.md).

## Ways to help

- **Report a bug.** [Open an issue](https://github.com/grovegs/Canopy/issues/new/choose) with the steps that lead to it. A bug we can repeat is a bug we can fix.
- **Try what we could not.** Real phones, two real computers, Windows, Linux, bigger games. Tell us what happened, also when it simply worked.
- **Fix something small.** Bugs, unclear texts and wrong documentation can go straight into a pull request.
- **Bring your engine or your agent.** We want Canopy to work with more of both. See [Add an engine or an agent](#add-an-engine-or-an-agent).
- **Suggest a feature.** Open an issue first and wait for an answer before you write the code. It would be a pity to turn down finished work.

Security problems never go into an issue. See [SECURITY.md](SECURITY.md).

## What fits

Canopy leaves three things to the person: say what you want, play it, decide. That is also how we choose features.

**It belongs in Canopy** when it helps to say, play or decide, or to keep several jobs apart.

**It does not** when it brings the editor back. We will turn down:

- a code editor, a file tree, an inspector or a terminal
- buttons for what the agent already does, such as Play or Recompile
- logs and tool output in the chat
- anything that skips a permission, touches the credentials of an agent, or opens a connection without authentication
- large refactorings and new dependencies that nobody asked for

## Set up

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). The tests of HTML games download [Electron](https://www.electronjs.org) once into the temporary folder. [Node.js](https://nodejs.org) is only for the formatter of JSON and Markdown.

```bash
git clone https://github.com/grovegs/Canopy.git
cd Canopy
dotnet build
dotnet test
dotnet run --project src/GroveGames.Canopy.Desktop -- sandbox/HtmlGame
```

`sandbox/HtmlGame` is a small game to try things with. For a Unity project use `sandbox/UnityApplication`, with the [Unity CLI](https://docs.unity.com/en-us/unity-cli).

Some parts need more:

| Part                           | How                                                                                                                             |
| ------------------------------ | ------------------------------------------------------------------------------------------------------------------------------- |
| Native AOT app                 | `src/GroveGames.Canopy.Desktop/MacOS/bundle.sh`, needs the Xcode command line tools                                             |
| Installers                     | `MacOS/dmg.sh`, `Windows/setup.ps1` and `Linux/package.sh` in the same project; each says what it needs                         |
| iOS and Android                | Not in `Canopy.slnx`, because they need workloads. See [the phone app](docs/install.md#the-phone-app)                           |
| Unity native plugin            | `src/GroveGames.Canopy.Unity/Native/build.sh` after a change to `CanopySurface.mm`; commit the new `.dylib`                     |
| Graphics module for HTML games | `src/GroveGames.Canopy.Host/Engines/Html/Native/build.sh` after a change to `CanopyPictures.mm`; commit the new `pictures.node` |

## Find your way

| Path                                    | What                                                   |
| --------------------------------------- | ------------------------------------------------------ |
| `docs/design.md`                        | Why Canopy is built the way it is. The source of truth |
| `CLAUDE.md`                             | The rules for code, for people and agents alike        |
| `src/GroveGames.Canopy.Host`            | Agents, engines and tabs, without any UI               |
| `src/GroveGames.Canopy.Server`          | Lets other devices in                                  |
| `src/GroveGames.Canopy.App`             | The interface, shared by all apps                      |
| `src/GroveGames.Canopy.Desktop`         | The desktop app                                        |
| `src/GroveGames.Canopy.iOS`, `.Android` | The mobile apps                                        |
| `src/GroveGames.Canopy.Unity`           | The Unity package `com.grovegames.canopy`              |
| `tests/`, `sandbox/`                    | Tests, and small apps to try things with               |
| `spikes/`, `archive/`                   | Old experiments. Read them, do not build on them       |

## Add an engine or an agent

Unreal, GameMaker, Defold, your own engine, another coding agent: all are welcome. Open an issue first, so that we can help and nobody does the same work twice. You do not need to finish it alone. A working start on one system is useful too.

**An engine** goes into `src/GroveGames.Canopy.Host/Engines/<Name>` and implements `IEngine`. Nothing outside that folder knows its name, except the line in `CanopyApplication` that adds it. It has to

- open the project without showing the editor, and close it without losing work
- give Canopy the picture of the running game, and take pointer and keyboard input
- say in `instructions.md` how the agent runs, stops and checks the game
- turn everything the engine asks into a question in the tab, and never answer for the user

The picture can come in two ways. If the engine can share it on the graphics card, as Unity does on a Mac, that is the fastest. Otherwise send every picture as NV12, the format video encoders take: a header of 16 bytes, one byte of light for each pixel, then one pair of color bytes for every four pixels, in BT.601 video range. `Nv12Picture` writes the header and checks what arrives. Convert the colors on the graphics card if you can, and never send JPEG or PNG: making and reading them is too slow for 60 pictures a second.

`Html` is the easiest one to read first, because it needs no engine. `Godot` shows a game that sends its picture over a socket, `Unity` does both: it shares the picture on the graphics card on a Mac, and sends NV12 elsewhere.

**An agent** here is a coding agent for the command line, such as Claude Code or Codex, not a model such as Claude Opus or GPT. People install it and sign in to it themselves, and it asks before it does something. If it speaks the [Agent Client Protocol](https://agentclientprotocol.com), it is mostly an entry in `AcpAgentInfo` and a line in `CanopyApplication`. If not, it implements `IAgent`, as `ClaudeAgent` does. Record what the real tool sends, and test against the recording.

## Write the change

[CLAUDE.md](CLAUDE.md) has all the rules. These surprise people most:

- Canopy is published with Native AOT: no reflection, and no warnings.
- No primary constructors. Private fields are named `_camelCase`.
- What runs for every frame, input or network message allocates nothing.
- No comments, except for truly low-level work such as who frees native memory. Reasons go in `docs/design.md`.
- Everything is in English, including commits.

A change in behavior needs a test. If it changes how something is designed, change `docs/design.md` in the same pull request.

### With an AI agent

Canopy is made with agents, so your change may be too. The rule is the same as for code you typed: **you understand it, you tried it, and you can explain it.** Agents read `CLAUDE.md` by themselves. Write the issue and the pull request for people: short, and only what you checked. We close pull requests whose author cannot answer questions about them.

## Open the pull request

1. Run the checks:

    ```bash
    dotnet build
    dotnet format --verify-no-changes
    dotnet test
    npx prettier --check "**/*.{json,md}"
    ```

2. Keep it to one thing. Two small pull requests are read sooner than one large one.
3. Give it a title in the style of [Conventional Commits](https://www.conventionalcommits.org), such as `fix: keep the game's size after a restart`. It becomes the commit, because we squash.
4. Say what changes for the user and how you tried it. Add a picture when something looks different.

A maintainer reviews it, and `Checks Passed` has to be green. What you contribute is under the [MIT license](LICENSE), like the rest of Canopy.
