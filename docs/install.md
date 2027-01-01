# Installing Canopy

## 1. Get Canopy

Download the [latest version](https://github.com/grovegs/Canopy/releases/latest). Versions that end in `-dev` are for testing and install as **Canopy Dev**, next to Canopy. They are on the [releases page](https://github.com/grovegs/Canopy/releases).

| System                | File                 | Then                                                                                                                     |
| --------------------- | -------------------- | ------------------------------------------------------------------------------------------------------------------------ |
| macOS (Apple silicon) | `…-macos-arm64.dmg`  | Open it and drag Canopy to your applications                                                                             |
| Windows (x64)         | `…-setup.exe`        | Run it. Windows warns, because the setup is not signed yet: choose **More info → Run anyway**. It needs no administrator |
| Debian, Ubuntu (x64)  | `…-linux-x64.deb`    | `sudo apt install ./Canopy-*.deb`                                                                                        |
| Other Linux (x64)     | `…-linux-x64.tar.gz` | Unpack it and start `Canopy`                                                                                             |

`SHA256SUMS.txt` on the same page tells whether a download is intact. When there is a newer version, Canopy shows **Update** at the top right. One click downloads it and opens it with your tabs. On Linux it leads to the download page, and you install the newer version over the old one. Versions up to 0.4.1 cannot do this yet.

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

Canopy runs a command-line agent with your own account. One is enough. Open a project, choose an agent, and Canopy offers to install it and to start its sign-in. Codex needs [Node.js](https://nodejs.org) first.

You can also install one yourself:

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

A folder with an `index.html`. Canopy runs it in a browser of its own, [Electron](https://www.electronjs.org). It asks before it downloads it the first time (120 to 160 MB). On Ubuntu, the `.deb` also allows this browser to use its sandbox. With the archive or your own build, do that once:

```bash
sudo cp canopy-browser /etc/apparmor.d/ && sudo apparmor_parser --replace /etc/apparmor.d/canopy-browser
```

The file is in the archive, and in the repository in `src/GroveGames.Canopy.Desktop/Linux`. A page that needs a build step, such as Vite, does not work yet.

### Unity

1. Install the [Unity CLI](https://docs.unity.com/en-us/unity-cli). Canopy opens and closes the Editor with it, and the agent uses it too.
2. Use Unity 6 or later, with the Editor version of your project installed.
3. Close the Editor, and open the project folder in Canopy. If the project does not have the Canopy package yet, Canopy offers to add it.

You can also add the package yourself. In the Editor, open **Window → Package Manager → + → Install package from git URL** and enter the address with the version of your Canopy at the end:

```text
https://github.com/grovegs/Canopy.git#upm/v0.6.0-dev
```

If you built Canopy yourself, use `https://github.com/grovegs/Canopy.git?path=src/GroveGames.Canopy.Unity/Packages/com.grovegames.canopy`. When you update Canopy, change the version in `Packages/manifest.json` too.

On Linux the Editor needs a desktop session, also though its window never shows.

The package works only in the Editor and adds nothing to your builds. If your game still uses the old Input Manager, the picture works but your clicks and keys do not arrive: they come through the Input System.

### Godot

Install Godot 4.6 or later, the .NET edition for a C# project. Your project needs no changes.

- **macOS:** put it in the Applications folder.
- **Windows and Linux:** open your project in Godot once, so that Canopy knows where Godot is. On a Wayland desktop you need XWayland, which nearly all have.

If Canopy does not find it, set `CANOPY_GODOT` to its path.

## 4. Connect another device

A computer needs Canopy, a phone or tablet needs [the phone app](#the-phone-app).

1. Click **This Mac ▾** at the top left (**This computer** on Windows and Linux), choose **Use this Mac from another device…** and turn it on. A QR code appears.
2. Scan it with the camera of the phone or tablet. For a computer choose **Copy link for a computer**, and paste it there under **Connect to another computer…**.
3. Your computer asks whether to allow the device. Choose **Allow**.

A code or link works once and for 5 minutes. For the next device open the same page again, it shows a new code. Whoever connects can do everything your agents can do, so allow only your own devices. You can remove a device in the same place.

On the same network the devices connect directly. From anywhere else they go through a free Cloudflare tunnel that Canopy opens by itself, so you need no account and no change in your router. Your computer has to be awake and Canopy open. After you close Canopy and open it again, connect once on the same network, so that your other devices learn the new address.

### The phone app

Get it from the [App Store](https://apps.apple.com/app/id6853216088) for iPhone and iPad, or from [Google Play](https://play.google.com/store/apps/details?id=com.grovegames.canopy) for Android.

You can also build it yourself from the `Canopy` folder that you [cloned](#or-build-it-yourself). Build it again when you update Canopy on your computer.

#### Android

You need JDK 21 and the [Android SDK](https://developer.android.com/studio) with API 37. Connect the phone with USB debugging turned on:

```bash
dotnet workload install android
dotnet publish src/GroveGames.Canopy.Android -c Release
adb install -r src/GroveGames.Canopy.Android/bin/Release/net11.0-android/publish/com.grovegames.canopy-Signed.apk
```

If the build does not find them, add `-p:AndroidSdkDirectory=…` and `-p:JavaSdkDirectory=…`.

#### iPhone and iPad

You need a Mac with Xcode, and an Apple account for signing. An app id belongs to one account, so choose your own instead of `com.example.canopy`:

1. In Xcode, make an empty iOS app with that id and your team, and run it once on your device. Xcode then creates the certificate and the profile, and allows the device.
2. Build Canopy with the same id and install it:

    ```bash
    dotnet workload install ios
    dotnet build src/GroveGames.Canopy.iOS -c Release -r ios-arm64 -p:ApplicationId=com.example.canopy
    xcrun devicectl device install app --device "My iPhone" src/GroveGames.Canopy.iOS/bin/Release/net11.0-ios/ios-arm64/Canopy.app
    ```

With a free Apple account the app works for 7 days, then you install it again. The [design document](design.md#building) says which version of Xcode fits.

## Removing Canopy

Delete the app. Settings, conversations and git worktrees are in `~/.canopy`. The folder of an open tab may hold work that is nowhere else, so close your tabs in Canopy before you delete that folder. The work of closed tabs is in your own repository, on branches that start with `canopy/` and in `refs/canopy/`.

## Something does not work

- **The agent is not found.** Run its command in a terminal, for example `claude --version`. If that works, restart Canopy.
- **Unity does not open.** Run `unity --version` in a terminal, and check that the Editor version of your project is installed.
- **The game view stays empty.** The engine opens once you are signed in to the agent. With Unity, the agent then starts the game: ask for it in the chat. If it stays empty while the game runs, the Canopy package in your project has another version than your Canopy.
- **Another device cannot connect.** Check that your computer is awake and that its firewall lets Canopy accept connections. If it was restarted, connect once on the same network. Update Canopy on both devices.

Still stuck? [Open an issue](https://github.com/grovegs/Canopy/issues/new/choose).
