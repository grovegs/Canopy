<div align="center">

<img src="logo/canopy.svg" width="112" alt="" />

# Canopy

**Say what you want, play it, decide.**<br />
Your game on the left, your coding agent on the right, and the engine out of sight.

[Install](docs/install.md) · [Contribute](CONTRIBUTING.md) · [Design](docs/design.md) · [Security](SECURITY.md) · [Privacy](PRIVACY.md)

[![Checks](https://github.com/grovegs/Canopy/actions/workflows/checks.yml/badge.svg)](https://github.com/grovegs/Canopy/actions/workflows/checks.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

</div>

![Canopy on a Mac: a running game on the left, and on the right the chat with the agent that is changing it](docs/images/desktop.png)

Canopy is a desktop app for making games with AI coding agents. Every job gets a tab with its own agent, engine and running game. You can open the same tabs on another computer or a phone, and play from there.

> [!NOTE]
> Canopy is young. The [first versions](https://github.com/grovegs/Canopy/releases/latest) are out, and some parts have only been tried in tests. [What works today](#what-works-today) says which.

## Why

Game engines are built around their editor: one person, one project, one window full of panels, and every change made by hand. With AI agents we no longer work like that.

**The editor became the slow part.** We say what we want, an agent makes the change, and we play the game to see if it feels right. The editor is still needed, but as a tool of the agent, not as the place where we spend the day.

**One job at a time is not enough.** While an agent is busy, there is time to start the next thing: a feature here, a bug there, another game in between. But a Unity project opens in one Editor at a time, every Editor wants your screen, and you have to remember which one is waiting for you.

**Away from the desk you were blind.** You can write to an agent from anywhere, but you cannot see the game. You wait for a screenshot or a video, and neither tells you how a jump feels.

So Canopy keeps what a person still has to do, and moves the rest out of the way. It does not replace your engine. Your project stays a normal project, and you can open it in its editor whenever you like.

## What you get

- **The real game, live.** You see the running game, not a recording, and your clicks, taps and keys go straight into it.
- **A quiet chat.** You see the conversation and what needs your permission. No logs and no tool output.
- **A tab for every job.** Work on several games at once, or several times on the same one: each tab has its own git branch. Close it when you like, and open it again with its changes and its chat. A tab tells you when it needs you.
- **No engine to look after.** Canopy opens the engine with the tab and closes it again. The agent runs the game, stops it and recompiles.
- **Your agent, your account.** Canopy runs the command-line agent you installed, as it is. It never sees your credentials and never skips a permission.
- **From your other devices, and only yours.** Pair a phone with a QR code, or another computer with a link. The connection is encrypted from device to device, and nothing listens until you turn it on. On the same network it is direct, and from elsewhere it goes through a free Cloudflare tunnel that sees only encrypted data.

<p align="center">
  <img src="docs/images/phone.png" width="760" alt="Canopy on a phone: the list of tabs, a chat, and the game being played" />
</p>

## What works today

### Game engines

| Engine              | macOS (Apple silicon) | Windows | Linux |
| ------------------- | :-------------------: | :-----: | :---: |
| HTML games          |           ✓           |    ✓    |   ✓   |
| Unity 6             |           ✓           |  ✓ \*   | ✓ \*  |
| Godot 4.6 and later |           ✓           |    ✓    |   ✓   |

\* New. It works from opening the project to closing it, but was only tried on machines without a graphics card, so we cannot say how fast it is. [Tell us](https://github.com/grovegs/Canopy/issues) how it runs on yours.

### Coding agents

| Agent                                                             | Made by   | Tried so far                                                 |
| ----------------------------------------------------------------- | --------- | ------------------------------------------------------------ |
| [Claude Code](https://claude.com/product/claude-code)             | Anthropic | Chat, edits, commands and permissions, against a test server |
| [Codex](https://github.com/openai/codex)                          | OpenAI    | The same                                                     |
| [Antigravity](https://antigravity.google/product/antigravity-cli) | Google    | The same                                                     |
| [Grok Build](https://x.ai/cli)                                    | xAI       | Starting it and choosing a model                             |

You install the agent and sign in with your own account. All but Claude Code connect over the [Agent Client Protocol](https://agentclientprotocol.com).

### Good to know

- **Other devices:** reaching your tabs from another device works with a Mac. With Windows and Linux it was not tried yet.
- **Phones and tablets:** the app is on the [App Store](https://apps.apple.com/app/id6853216088) for iPhone and iPad, and on [Google Play](https://play.google.com/store/apps/details?id=com.grovegames.canopy) for Android. It shows what runs on your computer, so it needs Canopy there too.
- **Missing yours?** More engines and more agents are welcome. The guide says [how to add one](CONTRIBUTING.md#add-an-engine-or-an-agent).
- **Next:** what comes and in which order is in the [design document](docs/design.md).

## Try it

1. [Download Canopy](https://github.com/grovegs/Canopy/releases/latest) for macOS, Windows or Linux and install it.
2. Install [Claude Code](https://code.claude.com/docs) or [another agent](docs/install.md#2-install-an-agent).
3. Get the small game in this repository, and open its folder `sandbox/HtmlGame` in Canopy:

    ```bash
    git clone https://github.com/grovegs/Canopy.git
    ```

The game starts once you are signed in to Claude, which Canopy helps with. Then write in the chat, for example "make the fox jump higher". To use Canopy with your own Unity or Godot project, see the [installation guide](docs/install.md). It also says how to build Canopy yourself.

To play from your phone or tablet too, get the app and [connect it to your computer](docs/install.md#4-connect-another-device):

<p>
  <a href="https://apps.apple.com/app/id6853216088"><img src="https://toolbox.marketingtools.apple.com/api/badges/download-on-the-app-store/black/en-us" height="40" align="middle" alt="Download on the App Store" /></a>
  <a href="https://play.google.com/store/apps/details?id=com.grovegames.canopy"><img src="https://play.google.com/intl/en_us/badges/static/images/badges/en_badge_web_generic.png" height="59" align="middle" alt="Get it on Google Play" /></a>
</p>

## Contributing

Bug reports, ideas, new engines, new agents and pull requests are welcome, also the ones you made with an agent. Start with the [contribution guide](CONTRIBUTING.md). Please report security problems [in private](SECURITY.md).

## Thanks

The interface is made with [Avalonia](https://avaloniaui.net), which lets one codebase run on five systems. Thank you to the people behind it, and to everyone whose work is listed in the [third-party notices](THIRD_PARTY_NOTICES.md).

## License

Copyright © Grove Games. Canopy is open source under the [MIT license](LICENSE). The name and the logo are not part of it, see [trademarks](TRADEMARKS.md).

<br />

<div align="center">

<a href="https://grove.gs"><img src="docs/images/grove-games.svg" width="120" alt="Grove Games" /></a>

</div>
