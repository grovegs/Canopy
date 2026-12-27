# Installing Canopy

## 1. Get Canopy

Download it from the [releases page](https://github.com/grovegs/Canopy/releases). Versions that end in `-dev` are for testing and install as **Canopy Dev**, next to Canopy. So far there are only those.

| System                | File                 | Then                                                                                                                     |
| --------------------- | -------------------- | ------------------------------------------------------------------------------------------------------------------------ |
| macOS (Apple silicon) | `…-macos-arm64.dmg`  | Open it and drag Canopy to your applications                                                                             |
| Windows (x64)         | `…-setup.exe`        | Run it. Windows warns, because the setup is not signed yet: choose **More info → Run anyway**. It needs no administrator |
| Debian, Ubuntu (x64)  | `…-linux-x64.deb`    | `sudo apt install ./Canopy-*.deb`                                                                                        |
| Other Linux (x64)     | `…-linux-x64.tar.gz` | Unpack it and start `Canopy`                                                                                             |

`SHA256SUMS.txt` on the same page tells whether a download is intact. To update, install the newer version over the old one.

### Or build it yourself

You need [git](https://git-scm.com) and the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0).

```bash
git clone https://github.com/grovegs/Canopy.git
cd Canopy
dotnet run --project src/GroveGames.Canopy.Desktop
```

On a Mac with Apple silicon you can also make a real app, which starts faster. It needs the Xcode command line tools (`xcode-select --install`):

```bash
src/GroveGames.Canopy.Desktop/MacOS/bundle.sh ~/Applications
```

This writes `Canopy.app` into the folder you name and replaces the one that is there. To update, run `git pull` and build again.

## 2. Install an agent

Canopy runs a command-line agent that you install and sign in to. One is enough:

| Agent       | Install                                                        |
| ----------- | -------------------------------------------------------------- |
| Claude Code | `curl -fsSL https://claude.ai/install.sh \| bash`              |
| Codex       | `npm install -g @agentclientprotocol/codex-acp`                |
| Antigravity | `curl -fsSL https://antigravity.google/cli/install.sh \| bash` |
| Grok Build  | `curl -fsSL https://x.ai/cli/unified/install.sh \| bash`       |

`npm` comes with [Node.js](https://nodejs.org). On Windows, use these in PowerShell:

- Claude Code: `irm https://claude.ai/install.ps1 | iex`
- Antigravity: `irm https://antigravity.google/cli/install.ps1 | iex`
- Grok Build: `irm https://x.ai/cli/unified/install.ps1 | iex`

Canopy finds the installed agents by itself. If you are not signed in yet, it offers to start the agent's own sign-in. Agents use your account with their maker, with its price and limits.

## 3. Prepare your engine

### HTML games

A folder with an `index.html`. Canopy uses Chrome, Edge, Brave or Chromium. A page that needs a build step, such as Vite, does not work yet.

### Unity (macOS)

1. Install the [Unity CLI](https://docs.unity.com/en-us/unity-cli). Canopy opens and closes the Editor with it, and the agent uses it too.
2. Use Unity 6 or later, with the Editor version of your project installed.
3. Add the Canopy package. In the Editor, open **Window → Package Manager → + → Install package from git URL** and enter:

    ```text
    https://github.com/grovegs/Canopy.git?path=src/GroveGames.Canopy.Unity/Packages/com.grovegames.canopy#v0.1.0-dev
    ```

    The end is the version. Use the one of your Canopy, and change both together. If you built Canopy yourself, leave out `#` and what follows.

4. Close the Editor, and open the project folder in Canopy.

The package works only in the Editor and adds nothing to your builds. If your game still uses the old Input Manager, the picture works but your clicks and keys do not arrive: they come through the Input System.

### Godot (macOS)

Install Godot 4.6 or later in the Applications folder, the .NET edition for a C# project. If it is somewhere else, set `CANOPY_GODOT` to its path. Your project needs no changes.

## 4. Connect another device

1. Click **This Mac ▾** at the top left (**This computer** on Windows and Linux), choose **Allow access to this Mac…** and turn it on.
2. Choose **Show code for a phone** and scan it with the camera of the phone. For a computer choose **Copy link for a computer**, and paste it there under **Connect to another computer…**.
3. Your computer asks whether to allow the device. Choose **Allow**.

A link works once and for 5 minutes, and both devices must be on the same network. Whoever connects can do everything your agents can do, so allow only your own devices. You can remove a device in the same place.

The phone apps are not in a store yet. [Building them](design.md#building) needs extra tools.

## Removing Canopy

Delete the app. Settings, conversations and git worktrees are in `~/.canopy`. A worktree may hold work that is nowhere else, so look into `~/.canopy/worktrees` before you delete that folder.

## Something does not work

- **The agent is not found.** Run its command in a terminal, for example `claude --version`. If that works, restart Canopy.
- **Unity does not open.** Run `unity --version` in a terminal, and check that the Editor version of your project is installed.
- **The game view stays empty.** The engine opens once you are signed in to the agent. With Unity, the agent then starts the game: ask for it in the chat. If it stays empty while the game runs, the Canopy package in your project has another version than your Canopy.
- **Another device cannot connect.** Check that both are on the same network, and that the firewall lets Canopy accept connections.

Still stuck? [Open an issue](https://github.com/grovegs/Canopy/issues/new/choose).
