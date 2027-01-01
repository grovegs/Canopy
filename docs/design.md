# Canopy — Design Document

|                  |                                                   |
| ---------------- | ------------------------------------------------- |
| **Product**      | Canopy, by Grove Games                            |
| **Repository**   | `grovegs/Canopy`                                  |
| **Status**       | Draft v0.2. N0, N1 (Claude only), N2 and N2b done |
| **Author**       | Onur Tanrıkulu                                    |
| **Last updated** | 2026-12-26                                        |
| **Replaces**     | [v0.1, the phone PWA](archive/design-v0.1-pwa.md) |

> A native desktop app for developing a game: the running game on the left, a chat with an AI agent on the right. The agent is a CLI the user already has, such as Claude. The mobile app is the same interface, connected to the desktop.

Text marked **(proposed)** is a suggestion that has not been decided or tested.

---

## 1. Goals and non-goals

### Why

With agents, the person says what they want, plays the result and decides. The editor becomes a tool of the agent, and several jobs run at the same time. Engines are built for the opposite: one person who does everything by hand, in one editor, on one project. From afar it is worse: an agent can be reached from anywhere, but the game only comes back as a screenshot or a video, and a game has to be played to be judged. Canopy is the place for the part that is left to the person. The README tells it in full.

When a feature is in doubt, this decides: it belongs in Canopy when it helps to say, play or decide, or to keep several jobs apart. It does not when it brings the editor back.

### Goals

1. **One window, with tabs.** Each tab is a project with its own agent, engine and live game, side by side with the chat. Tabs work in parallel, also on the same project. The engine's own editor stays out of sight.
2. **A chat, not a terminal.** The user signs in to a CLI agent and talks to it. Canopy shows the conversation and what needs an answer, never logs.
3. **A live game view.** 60 FPS, under 100 ms from tap to response, and at most 2 ms added to the engine's frame.
4. **Mobile is a remote view of the desktop.** It connects to Canopy, never to the engine.
5. **Any engine.** Canopy shows whatever connects and speaks its frame protocol. Unity first, then Godot and HTML games, then GroveEngine (.NET).
6. **Secure by default.** No remote access without authentication: whoever controls the agent controls the machine.

### Non-goals

- **Controlling the game.** No Play, Stop or Recompile buttons. Canopy opens a tab's engine and closes it with the tab. The agent does everything in between, through the engine's own CLI.
- IDE features: code editor, file tree, inspector.
- A general remote desktop.
- Multi-user collaboration.
- Loading third-party plugins at runtime.
- A paid UI framework. Only the free, MIT-licensed Avalonia packages.

---

## 2. User experience

```
┌ Game ✕ │ Game-2 ✕ │ + ───────────────────────┐
├───────────────────────────┬──────────────────┐
│                           │   make the jump  │
│       LIVE GAME VIEW      │      20% higher  │
│   clicks go to the game   │ Done, try it.    │
│                           │ [ message…     ] │
└───────────────────────────┴──────────────────┘
```

**Tabs.** A new tab asks for a project. Once the agent is signed in, the engine opens out of sight. Closing a tab asks only when its agent still works. Quitting Canopy asks once whether to go on, and this is the only point to turn back. After that the engine always closes, and the tab only asks about what stands in the way, such as unsaved changes. Quitting keeps the tabs for next time. A restored tab starts only when it is first looked at, so five tabs do not start five engines. A tab shows the icon of its game and the topic of its conversation: the first line the user wrote, or the name they gave it with a double-click. Before that it shows the name of the project. A game without an icon gets a drawing of its engine. The tooltip has the project, the engine, the branch and the folder. The project and the branch are also below the message box, or above it on a phone while the agent is idle. The branch says "Worktree" when the folder is a git worktree, so two tabs of one project are not mixed up. A dot on a tab shows that its agent works, an orange one that it waits for an answer. Tabs that do not fit scroll, also with the wheel of a mouse, and the selected one is always brought into view. "+" and the settings stay where they are.

**History.** A conversation belongs to a tab and continues where it stopped, after a restart and after closing the tab. "New chat" starts over with an agent that remembers nothing of it, and keeps the old conversation: "History" lists the earlier ones of the tab, and opening one continues it with what the agent knew. Both wait until the agent is done.

**Message box.** The text has the whole width and grows to 40% of the chat's height, so a long message can be read while it is written. Below it are a button for files, the model with its effort, the mode, "Stop" while the agent works, and "Send". Enter sends, Shift+Enter starts a new line.

- **While the agent works** the user can go on writing. Each message waits in a faded bubble at the end of the chat, above the box, with "Waiting" below it. It shows one line. A tap or click on it opens a menu: show the full message, send it now, edit it or remove it. Several messages are a stack with the newest in front, and "2 waiting" and "Send now" below it. A tap opens the stack, and "Show less" closes it. An agent that can take it gets it at once and reads it after its current step, in the middle of the work. The message moves into the chat at the moment the agent has it. With any other agent it waits until the work is done, and then everything that waits goes out together. A command such as `/compact` always waits, and goes out alone.
    - "Edit" puts one message into the box, and what was being written there is kept. "Send" puts the message back in its place, "Cancel" or Escape leaves it as it was, and then the kept text returns. "Remove" takes a message away. An agent that has not read it yet gives it back first.
    - "Send now" stops the agent, so that what waits is read at once. It stops the agent only once, however often it is pressed: a second stop would hit the agent while it reads the message. If the agent had already read the message when it stopped, Canopy sends it again. Several messages go together, so there is one "Send now" for all of them, below the stack and not in their menus.
    - A message also goes out when the agent's program ends unexpectedly, which starts it again.
    - Every device shows the same list. A device with a version before the list shows all of it as one message.
- **Files** are added with the button, dropped, or pasted. On this computer the agent gets the path. From another computer the file itself is sent, up to 100 MB, and the agent gets the path of the copy.
- **Commands:** a slash at the start of a message lists what the agent can do, with the commands and skills of the user and the project first. The arrow keys choose, Tab or Enter takes one. The commands of the engine come first (below).
- **Files of the project:** an at sign lists files whose path has the typed text. It is a way to name a file, not to browse.
- **The mode** says how often the agent asks. It has a button of its own that always shows its name, because people did not find it below the models, and its menu explains each mode in a line. On a computer it is below the message box, outside it, on the right next to the model, with the git repository and its branch on the left, so the box itself is one row. Each has an icon: the engine for the repository, the agent for the model, a shield for the mode. When the chat is narrow, the name of the branch gives way first and leaves its icon, because a part of the name says little. Then the name of the model leaves the icon of the agent. The name of the repository always stays. The repository has the name of its `origin`, or of its folder without one, because a project folder is often just called `Game`. A project without git has **Set up git** there instead. A phone shows only the repository, and a tap on it tells the engine and the branch. On a phone the mode and the model are in the box while the user writes, because the keyboard leaves no room below. On a narrow screen the model gives way, not the mode. It is never cut off: without room the part in brackets and the effort go first, and then only the icon of the agent is left.
- **Plan first** is one of the modes. The agent then changes nothing until the user agrees to its plan, and goes on by itself after that.
- **Model and effort** are whatever the agent offers. The choice belongs to the project and counts from the next message.
- **What is used** of the user's plan is a ring with its number, at the top right. It fills up as the plan is used, as in Claude, and the list says "used" too. It shows the window that is used the most, and turns orange from 80%. A limit of a single model does not count for the ring, only in the list that opens with a click: every window, its share and when it starts again. An agent that does not tell gets no ring (§7).

**Replies** are Markdown: headings, lists, bold, code and tables as plain text. The second line of a list item starts below its first. A line that an agent draws with characters, such as `★ Insight ─────`, becomes a real line that fits the width. A link shows its name and opens in the browser. Only `http` and `https` open, because the agent writes the address, and on a computer the tooltip shows where it leads. When the user has scrolled up, a button leads back to the end.

**Above the chat** are the topic of the chat, or "New chat" before the first message, and "⋯" right next to it. On a phone "⋯" is at the right, in one group with what is used of the plan. Its menu has everything that can be done with the chat and its project: a new chat, the history, another name, the size of the game, closing the tab and deleting it.

**Size of the game** is a page of the "⋯" menu, which shows the chosen one next to its name. It is changed rarely, so it has no place of its own: "Automatic", or one from a list such as 1080 × 1920. The user adds sizes to the list and removes them, and it is the same in every project, also from another computer. Which size is chosen belongs to the project. With "Automatic" the game follows the window. A size that does not fit the window is shown smaller, never cut. The size changes only the game: the chat stays on the right, and the border between them moves only when the user drags it. It is remembered, and is the same in every tab.

**Look.** Canopy looks like the other Grove Games tools: Rubik, the Grove green `#00873C` for the main action and for what is selected, and the dark colours of the Grove website. It is always dark, so the game stands out. The colours are in `CanopyApplication.axaml` and nowhere else, except the shade behind a dialog. Rubik is in the app, under the SIL Open Font License next to it.

**Logo.** Someone looks up from under the leaves: the agent, at the game it works on. It is a product of its own, so it does not follow the Grove logo. `logo/canopy.svg` is the source and `logo/generate.sh` makes the icons of all apps from it. Only the Android icon is a vector of its own, because its mask can be round and shows more at the edges. `launch_icon.xml`, which Android starts with, is a drawing of its own too. Its DEV badge sits closer to the middle for the same reason.

**Corners.** There are two scales, set once as `ControlCornerRadius` and `CardCornerRadius`. On a computer controls have 8 and cards, dialogs, bubbles and the message box 16. On a phone buttons are fully round and everything else has 24. A new shape takes one of these, not a number of its own.

Rubik is a sturdy font, so titles are Medium and only the largest ones SemiBold. macOS draws light text on a dark background 19 to 24% heavier than the font is (measured on macOS 15.4 with Avalonia 12.2.2). Canopy turns that off for itself with `AppleFontSmoothing`, unless the user has set it. The text options of Avalonia do not help at the sizes of the interface.

**Finding a game.** The list of recent projects and the list on the phone show the engine of each game. From six games on there is a search, and a choice of the engine when there is more than one. The icon of the agent is in the message box, next to its model, so that the two are not mixed up.

**Quiet until needed.** A tab shows its close button when it is selected or pointed at. Send turns green when there is something to send, and while the agent works an empty message box shows only Stop. Lines of the chat stay at a readable width on a wide screen.

**Other computers.** Another notebook, a tablet or a phone can use this Canopy. The connection is to the whole computer, never to one tab. A picker in front of the tabs chooses the computer, and the window then shows all of its tabs:

```
[ Studio Mac ▾ ] │ Enemy AI │ Level 3 ● │ +
```

"+" opens one of the recent projects of that computer, because its folders cannot be browsed from here, and closing a tab closes the engine there. The user's own tabs keep running and are back when they pick "This Mac". Tabs of two computers are never mixed in one row, because the same game on both would look the same. The picture comes only for the tab being looked at. Several devices can be connected at once and see the same conversation, and the first answer to a question closes it on all of them. With "Automatic" the game has the size of the window that opened or used it last.

The picker is also where all of remote access is set up, next to the tabs of the computers it is about:

```
✓ This Mac
  Studio Mac        2 tabs, 1 needs an answer
  Work PC           cannot be reached
  ─────────
  + Connect to another computer…
  Use this Mac from another device…
```

- **Connect to another computer** takes a link. The computer then stays in the list, and there can be any number of them. "✕" removes it. A computer that cannot be reached says why that may be and what to do, on the phone too: it has to be awake with Canopy open, and after a restart of Canopy the devices have to be on the same network once (§9). "Try again" does not wait for the next try, which comes after up to 30 seconds. A connection that breaks is not a computer that cannot be reached: for the first 10 seconds the app only says that it connects, and offers neither "Try again" nor a way to remove the computer.
- **Use this Mac from another device** is the other direction, and is off at first. Turning it on shows a QR code for phones and tablets, and offers a link to copy for computers. While it is on, the page opens with a new code, so the next device is as easy to add as the first. The row says what it opens and not "on" or "off", because it then looks like a switch that a click turns off. A code or link works once and for 5 minutes, and a new one replaces it. A new device connects only after the user allows it by name on this computer. The question brings the window to the front, and the other device says that it waits for the answer. The same page lists the devices, each with "Remove", which also ends its connection. While access is on, the picker has a green ring.

**Settings** has the sections General, with the version, the updates and the links about Canopy, and Other devices, which "Use this Mac from another device" opens too. It holds only what is about Canopy itself. What belongs to a chat or a project stays with it. A button at the right end of the tabs opens it, with the same icon as on the phone, and so does ⌘, or Ctrl+,. It opens as a popup over the dimmed window, because it belongs to neither the tabs nor the computer that is shown, and both stay as they are behind it. The ✕ at its top right, Escape and a click outside close it. It is not in the picker, which is only about computers.

**About Canopy** is a small window with the version, who made Canopy, help, support and the licenses. It opens from the application menu on macOS, where people look for it. Elsewhere the settings say the same.

On macOS the application menu has About, Settings and "Check for Updates…" as well. Without a menu of Canopy, Avalonia puts a window about itself there.

The tabs of the other computers are out of sight, so an orange dot at the picker says when one of them needs an answer.

Canopy chooses ports, addresses and frame rates itself.

Mobile shows the same game and chat in a layout of its own. It has no computer of its own in the picker.

**Acceptance scenario:** open Canopy, ask the agent for a gameplay change and to run the game, and try the change in the game view, without seeing the Unity Editor. Then do the same from a phone.

---

### Windows and sheets

One rule for each kind of thing, so nothing has to be learned twice:

- **A question or a message** opens in the middle, over what is there, and dims all of it, tabs too. It is short, may have one line to fill in such as a name, and has **Cancel** on the left and what it does on the right; on a phone the two share the width, and three answers go below each other. A message has only **OK**. Escape, the back gesture and a click beside it do the same as Cancel. The only one that needs a real answer is whether another device may connect, so a click beside it does nothing there.
- **A list to pick from, or something to type that needs explaining,** comes up from the bottom on a phone, where the thumb and the keyboard are, with a round × on the left and its title in the middle. Nothing comes from the bottom on a computer: there it is a menu or a dialog.
- **A place to look around**, such as the settings or the history of a chat, has a small × in the corner on a computer and the arrow at the top on a phone. Escape and the back gesture close it too.
- **Colors:** green is the way forward. Red letters are for what cannot be brought back, such as deleting a tab, and Enter does not choose it. Cancel never has a color, because it is the safe answer; on a computer it has no background either.
- **×** on a tab closes it, on a closed tab it deletes the tab. A bin removes a project from the list. Whatever cannot be undone asks first.
- **Motion** shows where something came from. On a phone a page that is opened comes in from the right and leaves to the right, and the one below it moves along: the list, the chat and settings, the game. A sheet comes up from the bottom and goes down again. The history slides over the chat. Questions and dialogs fade in and out on every device. A menu grows out of the button that opened it; on a phone it covers that button, upwards at the bottom and downwards at the top, so nothing is in two places. Tabs on a computer change at once. The animations run in the compositor (`Motions/`), so a chat that takes long to lay out does not make them jump, and none takes longer than 0.35 seconds. Where the system asks for less motion there is none, and a page or sheet moves only with the finger.
- **Swiping** closes what slid in. On a phone a page or the history follows a finger that moves to the right, from anywhere on it, and a sheet one that moves down. Letting go past the middle, or with a flick, closes it; otherwise it springs back. A sheet pulled up stretches a little, with the same elastic as the end of the chat. What scrolls sideways or up and down keeps its touch, and so do text boxes.
- **Corners** follow one scale. On a computer controls and rows have 8, menus 12, cards and dialogs 16. On a phone whatever lies over a page, such as a menu, a question or a sheet, has 28 like the message box, cards have 24, and buttons and boxes to write in are round at both ends. What sits in a corner follows it: a row in a menu has the corner of the menu minus the padding between them.
- **Menus** all have the same inside: the icon or the check mark in one column, the words in the next, and as much room at the sides as above and below.
- **Words:** a project is what you open, the game is what runs, a tab is one piece of work on a project. Folder is only the place on the disk.

## 3. Architecture

```
┌──────────────── Canopy.Desktop (one process) ─────────────────┐
│  App (Avalonia UI)                                            │
│    GameView ◄── shared GPU texture        ChatPane            │
│        │ pointer                              ▲ │ events      │
│  ──────┼──────────────────────────────────────┼─┼──────────── │
│  Host  ▼                                      │ ▼             │
│    game link        session, auth, publisher    agent session │
└────────┬────────────────────┬────────────────────────┬────────┘
         │ local socket       │ WebSocket              │ JSON lines
         │ + GPU texture      │ (chat, input,          ▼
         ▼                    ▼  H.264)             claude, codex,
   Unity Editor (hidden)   Canopy.iOS / .Android    any CLI
   + Canopy.Unity
```

- The **Host** is a library inside the desktop app, not a separate executable.
- How a picture gets to Canopy depends on the engine, the system and the graphics card, and is chosen while Canopy runs:
    1. An engine that can share its picture on the graphics card does. The pixels never pass through the processor. That is Unity and HTML games on macOS.
    2. Every other engine sends the **shared picture format**, `Nv12Picture`: a small header, the light of every pixel, then one color for four pixels (NV12, BT.601). It is what a video encoder takes, needs three eighths of the bytes of a plain picture, and costs little to make on a graphics card. That is Godot, HTML games and Unity on Windows and Linux, and the way in for a new engine.
- There is no JPEG on any of these ways. Making and reading one costs more than the bytes it saves on the same computer, and between devices H.264 is smaller.
- Mobile receives **encoded video** from the Host, because a GPU texture can't leave the machine.
- The agent is a **process that speaks JSON lines**. Host turns them into a few `AgentEvent`s.
- A tab lives in Host as an `IWorkspace`: `LocalWorkspace` runs the agent and the engine, `RemoteWorkspace` mirrors one of another computer. The UI draws both the same way and does not know which one it has. A workspace belongs to the UI thread, and messages from the network are handed over to it.

---

## 4. Projects

```
src/
├── GroveGames.Canopy.Host       net11.0           agents, engines, tabs, pairing and the remote protocol
├── GroveGames.Canopy.Server     net11.0           lets other devices in
├── GroveGames.Canopy.App        net11.0           the interface, on every device
├── GroveGames.Canopy.Desktop    net11.0           the app on a computer
├── GroveGames.Canopy.iOS        net11.0-ios       the app on an iPhone or iPad
├── GroveGames.Canopy.Android    net11.0-android   the app on Android
└── GroveGames.Canopy.Unity      UPM package       frame sharing, input
tests/                                             one test project for each of the first four
sandbox/                                           UnityApplication for the package, HtmlGame for a game without an engine, DotnetBenchmark for speed
spikes/, archive/                                  never referenced from src/
```

A project exists only when something forces a boundary:

| Project        | Reason                                                                       |
| -------------- | ---------------------------------------------------------------------------- |
| `Host`         | Must work without any UI                                                     |
| `Server`       | ASP.NET Core does not exist for iOS and Android                              |
| `App`          | Computers and phones share the chat, the game view and the tabs              |
| `iOS, Android` | Each needs its own SDK. They hold only the start of the app and its settings |

The phone apps reference Host too. They use its remote half and never start an agent or an engine.

`iOS` and `Android` are not in `Canopy.slnx`, because they need workloads that a normal .NET SDK and CI do not have. §8 says how to build them.

There is no Protocol project. A Unity package cannot reference a `net11.0` project, and what the two sides share is one 24-byte struct, so each side declares it. A test on the Host side checks the size.

The same holds for abstractions: an interface needs a second implementation, or a test that can't use the real thing. `IAgent` has both: Claude and the ACP agents, and tests can't sign in to a real one. `IEngine` has both too: GroveEngine is next, and tests can't open a real Editor.

Dependency rules:

- **Host never references Avalonia.** The separate project enforces it.
- Each project sets its own target framework. `Directory.Build.props` holds only what all of them share.

---

## 5. Engines

Canopy knows an engine in two places:

- **`IEngine`** in Host recognises a project folder, opens the engine, tells when it is gone, closes it, and gives the agent its instructions. `UnityCli` is the first.
- **An engine package** in the project connects to Canopy when a game starts running and speaks the protocol of §6.

Everything else, tabs, worktrees, history and the game view, knows no engine by name. Canopy opens and closes an engine itself instead of asking the agent, because that must also work when the agent is busy, signed out or gone, and costs no tokens.

**Whose engine it is.** Canopy closes only engines it opened. It recognises them by the `-canopyHidden` argument in the list of running programs, so it also finds one that an earlier Canopy left behind. An Editor the user opened is used as it is and never closed.

**Crashes.** When an engine is gone without Canopy closing it, Canopy opens it again. After three exits within a minute of opening it stops and offers "Try again".

**Questions.** An engine never shows a dialog in Canopy. Whatever it needs to ask comes back from `OpenAsync`, `WaitAsync` (while it is open) or `CloseAsync` as an `EngineResult` with a question, details and choices, and the tab shows it the same way for every engine. The first choice is the recommended one. A choice does one of two things:

| Choice     | What happens                                                                                                                             |
| ---------- | ---------------------------------------------------------------------------------------------------------------------------------------- |
| `Answer`   | The choice's value, which only the engine understands, goes back to it: with the same call again, or with `AnswerAsync` while it is open |
| `AskAgent` | The value goes to the agent as a message, and the engine opens when the agent is done                                                    |

A question can follow another one. While one waits, the tab has the orange dot. An engine asks before anything that changes or discards the user's files. No choice leaves an engine running when it should close: Canopy opened it, so Canopy closes it.

**Icons.** `FindGameIcon` returns the image the user chose for the game. For Unity that is the default icon in `ProjectSettings.asset`, else one of a platform, found by its GUID among the PNG and JPEG files in `Assets`. An HTML game uses an icon file next to its page, else the icon of the Unity project it is in, because such a game often is a folder in `StreamingAssets`.

**Instructions.** The agent gets them with `--append-system-prompt` for each session, from `Engines/Unity/instructions.md`. Nothing is copied into the project.

### Every tab on its own branch

An engine cannot open a folder twice, and two agents would overwrite each other. So each tab is a git worktree on its own branch, and the project folder is only where tabs come from. No tab is special. It is the same for every engine and agent.

The user sees three actions and no git words. What they add and open is a **project**, as in Unity Hub and Godot. "Game" is only the running game, and "folder" only where the project is on disk. The label below the chat still shows the branch on a computer.

| Action    | What happens                                                                                                              | Asks                                                                              |
| --------- | ------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------- |
| New tab   | A new branch from the newest state of the project, with an empty chat                                                     | Nothing                                                                           |
| Close tab | The folder is removed. The branch, what was not committed, and the chat stay, and the tab can be opened again from a list | Only if the agent still works, or the engine has something that is not saved      |
| Delete    | The changes, the branch, the folder and the chat are gone. A copy of the branch on GitHub stays                           | Once, with the number of changed files, because this is the only way to lose work |

- **What is work and what is not** is decided by git, not by the name of an engine. Tracked and new files are work. Ignored files, such as `Library`, `.godot` or `node_modules`, are side files that can be made again.
- **The newest state** is the last commit in the project folder. When its branch follows one on a server and has no commits of its own, Canopy fetches first, for at most ten seconds, and starts from there. The project folder itself is not changed. Changes there that are not committed are not in the tab, and the chat says how many there are.
- **Local settings**, ignored files whose name or folder starts with a dot, such as `.env`, are copied from the project into a new tab. All other ignored files stay behind.
- **Closing** first ends the agent and the engine. Canopy then records what was not committed in a hidden ref under `refs/canopy/`, compares the record with the folder, and only then removes the folder. When the tab opens again, those changes are uncommitted as before.
- **In doubt the folder stays:** when the record fails, a merge or rebase is not finished, there is another git repository inside, or more than 1 GB of new files is not ignored. The list says so, the tab opens in that folder again, and Canopy tries again at the next start. Folders that belong to no tab after a crash go the same way.
- **Quitting** keeps the folders of open tabs, because the tabs come back.
- **The list** is on the page of a new tab. Below each project is first **New tab**, because people did not see that the name of the project opens one, and then the tabs that were closed, each with the icon of a branch, newest first, named after the chat. The search finds them too. A tab without a chat, changes or commits is gone when it closes.
- **Add project** takes any folder and finds the project in it, because the file an engine opens is often deep inside, and Unity has none that people know. One project opens at once. Several are shown to choose from, with their place in the folder and the usual search. Without any, the page says so and the folder can still be opened for the agent. Every such question and message opens over the list, which stays where it is (`StartDialog`): as a dialog on a computer and as a sheet from the bottom on a phone, like the other questions. They follow the rules in "Windows and sheets". Canopy asks each engine `Supports` for the folder and up to four levels below, does not look inside a project it found, and leaves out hidden folders, `node_modules` and what git ignores. An HTML game counts only through its `index.html`, so a folder with fifty pages below one is one project. It stops at 100 projects or 5000 folders.
- **Remove from list** takes a project without an open tab off the page of a new tab and deletes its side files, so finished projects take no space. The project folder, the work of its closed tabs and their chats stay, and are back when the folder is opened again. In the list a project has a bin and each of its closed tabs an ×, as open tabs do. Both ask once and say what goes and what stays. A project whose folder is gone loses its side files at the next start.
- **Opening again** makes the folder from the branch and puts the changes back. If the branch is gone or in use elsewhere, the tab gets a new one with the same commits.
- **Projects used before 0.22** may have a chat in the project folder itself. It is in the list as well and opens there, but Canopy cannot delete it.
- **Canopy never removes** the project itself, a worktree the user made, or a branch with work that is nowhere else, unless the user chose Delete. Even then it deletes only branches it named itself (`canopy/…`).
- **Merging and pull requests** are up to the agent, as before. No buttons for them in the first version: some projects allow only pull requests.
- **Without git** a project works as today, directly in its folder and in one tab. A second tab names what is missing: git itself and how to install it on that computer, a repository, or the first commit.
- **Set up git** needs no agent and costs no tokens. Canopy offers it below the chat and when a second tab is opened, and does it only when the user asks for it. Git stays optional: when a second tab is wanted the first choice is the tab that is open, and setting up git opens no tab by itself. It downloads the `.gitignore` templates of [github/gitignore](https://github.com/github/gitignore) (CC0), the ones GitHub offers for a new repository, so Canopy keeps no list of its own: `IEngine.GetIgnoreTemplate` of every engine that knows the project, macOS and Windows. In two of our Unity games they leave exactly the files that are committed. Then it runs `git init` and commits. The Unity and Godot templates do not cover `.env` files and signing keys, so those go in `.git/info/exclude`, which stays on that computer. Without the internet it says so and changes nothing. A `.gitignore` that is there stays as it is. It uses the name in the user's git settings, or Canopy when there is none. It stops at another repository inside, more than 1 GB, or a folder around the home folder, says why, and takes back what it created. A folder that a repository around it does not have yet is left to the user, because that commit would be in a history Canopy did not start.

**How long a new tab takes.** Two of our games on a Mac (M2 Pro, Unity 6000.7.0f1, `-batchmode -quit`, one run each unless noted):

| Opened                                                         | MinimapArena | PicnicBusters |
| -------------------------------------------------------------- | ------------ | ------------- |
| New folder, no side files                                      | 91 s         | 104 s         |
| New folder, side files cloned from another folder              | 72 s         | 72 s          |
| Folder made again at the same path, with the side files it had | 19 s         | 21 s          |
| Folder that was open before                                    | 8 s          | 8 s           |

- Cloning is not the problem. APFS copied 6.8 GB in 13 s and hardly used space. In a folder with another path, Unity compiles all scripts again.
- So the tabs of a project take turns in a few fixed places, `~/.canopy/worktrees/<project>-<n>`. When a tab closes, its folders of side files are kept for the next tab, unless a set is already there. That is at most one set for each project, about 2 GB in these two games. Only projects in the list have one.
- Removing a folder took 4 s.
- Side files from another version of the engine do not help: Unity imported everything again.

Claude (2.1.358) continues a chat in a folder it has never seen; tried against a mock API. Codex and the others are not tried. If an agent cannot, it starts fresh and the chat says so. Packages referenced by a relative path outside the repository and submodules are missing in a tab.

### What is on disk

In `~/.canopy`, readable by the user only: `tabs.json` (open tabs and recent projects), `branches.json` (all tabs with a branch, open or closed), `sizes.json` (the sizes to choose from and the one each project has), `layout.json` (the border between game and chat), `agents/<agent>.json` (what is chosen about the agent of a project), `files` (what other devices sent for the agent), `worktrees/`, `tabs/<id>/` (what belongs to a closed tab), and `projects/<key>/` with the socket, the conversation, earlier ones in `chats/`, the engine log and recovered scenes. The key is the first 16 hex digits of the SHA-256 of the project's real path. An engine package computes the same key to find its own tab.

### Commands without the agent

Running the game needs no intelligence, so a message that is only one of these goes to the engine and not to the agent. It costs no tokens, works while the agent does something else, and works from a phone too. The answer is a line in the chat that the agent does not see and that is not saved.

| Command    | Engine      | Does                                                                      |
| ---------- | ----------- | ------------------------------------------------------------------------- |
| `/play`    | Unity       | Stops the game, compiles, and runs it from the start, or lists the errors |
| `/stop`    | Unity       | Stops the game                                                            |
| `/compile` | Unity       | Compiles and lists the errors                                             |
| `/restart` | Godot, HTML | Starts the game again. It already does that by itself after every change  |
| `/errors`  | All         | Lists what is wrong with the game, each error once                        |

Each engine names its own in `IEngine.Commands`. They win over a command of the agent with the same name, so they avoid the known ones: Claude has a skill `/run`. Tried with Unity 6000.7.0f1: `/play` takes 4 s, and `unity command editor.playmode` writes nothing when it worked, so its exit code counts.

There are still no buttons for this. The agent runs and compiles the game by itself while it works, and `unity recompile` gives it the errors in the same step.

### What the agent reads

The agent finds out what the game does by reading a file, and pays for every line of it. So Canopy keeps that file short, the same way for every engine:

- It holds only what the game writes and its errors, and starts over with every run. For Unity, the package writes `console.log`, with compile errors and the first lines of a stack.
- A line that repeats is written ten times. A game that fails in every frame would otherwise write it 60 times a second.
- After 500 lines only errors go on, up to 100 more.

The log of the Unity Editor stays in `engine.log`, which the agent is not told about. In one run with 700 log lines it had 543 KB, and `console.log` 8 KB. It also has the user's **Unity access token** in it, which has no place in a conversation.

### 5.1 Running Unity out of sight

On macOS the Editor runs with its windows hidden, and on Windows and Linux in batch mode, where it has none (see the end of this section).

Tested on Unity 6000.3.26f1 and 6000.7.0f1. On macOS the package hides the Editor when it is started with `-canopyHidden`:

| Way to start                                       | Result                                                                                                                           |
| -------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------- |
| `unity open --batchmode`                           | No window, but no camera renders and there is no end of frame, so there is **no real game picture**. Good for testing the plugin |
| Normal Editor with its windows hidden (**chosen**) | The Game view renders normally, including overlay UI. Play mode starts in about 6 s; the splash shows for about 0.2 s            |

The hidden Editor needs:

- Windows kept open but fully transparent and click-through, and no Dock icon (accessory policy).
- An App Nap exemption (`NSActivityLatencyCritical`), or macOS throttles an app nobody sees.
- **A wake-up on every update while Canopy shows the game.** While the screen of the Mac is locked, Unity wakes itself only 10 times a second, and so did the game someone played from another device. The package calls the Editor's own `EditorApplication.SignalTick` from `EditorApplication.update`: 10.0 frames a second became 58.6 (6000.7.0f1, macOS 15.4.1, 2026-12-30). It is not a public method, so the package goes on without it where it is missing. 6000.3.26f1 has it too, but was not measured.
- **A clean exit:** leave Play mode, then quit.
- **No dialogs**, because nobody could see them. What matters becomes a question in the tab (§5):

| Dialog                             | What Canopy does (tested on 6000.7.0f1)                                                                                                                                                                                                                                                                                                                                           |
| ---------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Scene backups found, after a crash | Moves `Temp/__Backupscenes` to `recovered/` before opening. Nothing is lost, and Unity does not ask                                                                                                                                                                                                                                                                               |
| Unity Bug Reporter                 | Sets `UNITY_DONOTSTARTBUGREPORTER=1`, which is not documented                                                                                                                                                                                                                                                                                                                     |
| Enter Safe Mode?                   | **Question:** let the agent fix the errors, or try again. No option skips the dialog (`-ignoreCompilerErrors` has no effect) and Safe Mode takes no commands, so Canopy reads the errors from the log and ends the waiting Editor                                                                                                                                                 |
| API update                         | **Question:** let the agent update the scripts, or open without updating. Recognised by `[API Updater] Updated Files:` in the log. Unity has changed nothing at that point, and does not ask again until scripts change                                                                                                                                                           |
| Project made with another version  | No dialog: the `unity` command refuses when that version is not installed, and the tab shows its message. Canopy never opens a project with another version by itself                                                                                                                                                                                                             |
| Unsaved changes, when closing      | **Question:** save and close, or close without saving. Canopy asks the Editor itself, because `unity close --if-saved` only looks at scenes and not at a prefab that is being edited. `unity close` never saves, so Canopy does; a scene without a name becomes `Assets/Untitled.unity`                                                                                           |
| Three Editors are already open     | **Question:** try again, or open one more because the plan allows it. Unity's terms allow three Editors at the same time on one computer "unless your Offering Identification permits more" (Editor terms, section 2.8, updated 16 November 2026). Unity does not say that it enforces this, so Canopy counts the running Editors, its own and the user's, without import workers |
| Unity does not close               | **Question:** try again, or force it to close                                                                                                                                                                                                                                                                                                                                     |

**One folder, several paths.** `unity open` starts the Editor with the path that Unity Hub has for the project, which may lead there through a link. So Canopy compares the real folders when it looks for a running Editor, not the texts.

**Dialogs while the Editor is open.** Unity also asks later, for example when the agent writes a script with an old API. The Editor then stands still, and the `unity` command reports the dialog but cannot answer it. So the package's native plugin looks for an alert twice a second. It writes the texts and buttons to `dialog.json` in the project's `~/.canopy` folder, the tab shows them, and the plugin presses the button named in `dialog-answer`. This works on macOS alerts of any Editor version, without Unity's own `EditorDialogEvents` (6000.7 and later). Closing the tab asks the same question first, because the Editor cannot close before it is answered. Not covered: dialogs Unity draws itself, file pickers, and dialogs before the package is loaded other than the ones above (Q2).

macOS itself asks once whether Canopy may use the folder a project is in. Until the user answers, the engine does not start.

Canopy uses the `unity` CLI (1.0.1) to open and close: `unity open --until-ready` and `unity close --if-saved`. The agent uses `unity recompile` and `unity command editor.playmode start` and `stop`. They need `com.unity.pipeline`, which the Canopy package depends on.

**The package.** When a project does not have it, Canopy asks and adds one line to `Packages/manifest.json` after a click, with the tag of its own version (`upm/v1.2.3`). A local build has no tag and takes the newest package of the repository. Everything else in the file stays as it is. When Canopy cannot change the file, it shows the address for the Package Manager.

**Windows and Linux.** `unity open --batchmode` starts the Editor without a window, and there, unlike on macOS, it still draws the game with everything on top of it. So nothing has to be hidden. What is different:

- **Picture.** The package sends the shared picture format. A compute shader makes NV12 of the Game view, `AsyncGPUReadback` brings it to memory without waiting for it, and a thread sends it. Three pictures at most are on the way; when none is free, that frame is skipped. The picture is about two frames late. While nobody watches, Canopy says so and the package makes no pictures.
- **Connection.** Linux uses the same Unix socket as macOS. The Mono of Unity was not counted on to have them on Windows, so there it is a port of 127.0.0.1, open only while the tab is. Its number and a secret of 32 random bytes are in `game.port`, in the project's `~/.canopy` folder. The game sends the secret first, and Canopy sends nothing and reads nothing else before that.
- **Dialogs.** In batch mode Unity shows none and answers "No" or "Cancel" itself, so it changes nothing that the user did not ask for. With compile errors it ends instead of asking for Safe Mode, and Canopy asks the same question from the log as on macOS. What it does with a script that uses an old API was not tried.
- **Linux needs a desktop session.** Without `DISPLAY` the Editor ends at once.
- **The Unity CLI** is in `~/.local/bin` on Linux and in `%LOCALAPPDATA%\Unity\bin` on Windows, not in `~/.unity/bin`.

Tried on 2027-01-01 with Unity 6000.7.0f1 on GitHub's Windows (Direct3D 12) and Linux (OpenGL) machines, through Canopy's own `UnityCli`: opening, playing, clicks, keys and scrolling, a new size, pausing, compile errors, unsaved scenes and closing. They have no graphics card, so 8 and 21 pictures a second there say nothing about a real computer (Q14). The same way on a Mac (M2 Pro) gave 59.

### 5.2 HTML games

A game can be a web page, also inside a Unity project that only wraps it for the stores. Such a project has no game in the Unity Editor, so Canopy runs the page itself. `HtmlEngine` is an `IEngine` like the others.

- **Which projects.** A folder with an `index.html`, or a Unity project with one in a folder of `Assets/StreamingAssets`. There the page wins over Unity, which stays closed. The agent still uses Unity for builds. When the game is later remade in Unity and the page is gone, the same folder opens Unity.
- **How it runs.** In a browser of Canopy's own: [Electron](https://www.electronjs.org), which is Chromium with the usual video and sound formats. It has no window and no place in the Dock. What the game saves stays in the project's `~/.canopy` folder.
- **Why not the browser of the user.** Canopy did that until 0.18. On macOS the system finds a running app by its path, so while Canopy ran Edge or Chrome out of sight, a click on its icon only brought the hidden one to the front and no window came. It also needed an extension to get the picture, and a Mac may have no such browser. Rejected as well: a copy of the user's browser (it stays when the user removes the original), Chrome for Testing (190 MB or more, made for tests, and its terms do not say that others may hand it out), plain Chromium (no H.264 or AAC, which games use), and CEF (the same, and much more work to connect).
- **Asked before it is added.** Canopy does not contain the browser. The first HTML game asks with an `EngineResult.Question`, as Unity does for its package. On a yes, Canopy downloads the pinned version from the releases of Electron on GitHub (120 to 160 MB), compares its SHA-256 and unpacks it in `~/.canopy/browsers`, once for all games. When a new version of Canopy pins a newer one, it asks again, and "Not now" runs the old one. The old one is removed after the update. A new major version of Electron comes every 8 weeks and the latest three get fixes, so `BrowserRelease` needs a look with every release.
- **The first start on Linux.** Linux does not start a file that is open for writing. Canopy closes what it unpacks, but a program that it starts at the same moment holds a copy of the open file for some milliseconds. The browser then did not start ("Text file busy"), in about 1 of 75 runs of all tests. So on Linux a program that was just downloaded counts as ready only after it has told its version once. The same goes for `cloudflared`.
- **What Canopy changes in it.** Only on macOS, `LSUIElement` in its `Info.plist`, so that no icon jumps up in the Dock while it starts. The system still starts it (tried with Electron 45.8.3 on macOS 15).
- **Saves from before.** The first start copies `Local Storage` and `IndexedDB` from the profile of the earlier browser. The originals stay (tried from Edge 159 to Electron 45.8.3).
- **What the page may do.** It runs in the sandbox of Chromium and has no access to Node.js. Electron allows a page everything unless it is told otherwise, so Canopy allows full screen, the pointer and keyboard lock and writing to the clipboard, and denies the rest, such as the camera and the location. New windows and downloads are denied too.
- **Nothing of it may show.** Electron opens a box of its own for `alert` and `confirm`, next to the question of Canopy, and stopped for that on Linux. The script takes over its internal `-run-dialog` event, so only the DevTools protocol answers. A page that goes full screen made the hidden window visible, which `disableHtmlFullscreenWindowResize` prevents. Choosing a file and printing do nothing, and a page that asks before it is left is left anyway, or a changed file would not reload it.
- **The pointer lock.** A hidden window of Electron refuses it (`WrongDocumentError`), and `movementX` counts the pixels of the picture instead of those of the page. Games that look around with the mouse need both. `Runner/page.js` runs in the page before the game and does the lock itself: the place stays, the movement counts, and Escape ends it. With Edge 159 both worked without help.
- **The game is a page in a page.** When an offscreen window of Electron changes its size, Chromium drops every canvas that is not drawn again, 2D and WebGL. A game that draws its map once then loses it, although `getImageData` still has the pixels. Neither another order, a zoom, a scale nor a repaint brings it back (tried with Electron 45.8.3, and reported by others for 43 and 44). So the window holds only a `<webview>` that fills it, and the game runs in there, where Chromium resizes it as in a normal window and nothing is lost. Both pages get `Emulation.setFocusEmulationEnabled`, or the game misses keys until the first click. `RenderDocument` is turned off: with it, the `<webview>` stayed black in about one of six starts on a slow computer, and reloading did not help. Without it, in none of 84. After each navigation, no picture is sent until the page has loaded and drawn two frames, or for two seconds at most. Before that the page around it is black, Chromium ignores input, and many games show their parts without style. Until then the last picture stays.
- **Resizing.** While Electron resizes the window, a picture can be empty, 0×0. The script skips it and asks for another. The game gets its new zoom and size at once, but draws them later, so for a moment the picture has the new size and the old scale. On a slowed-down Mac the first picture after a new size was wrong in 7 of 10 starts. Counting drawn frames only makes it rarer: with five it was still wrong in 6 of 72 sizes on a busy Mac. So the script waits until the page has its new size, and then for proof. Asking the page for a screenshot was not enough: it says what the page has drawn, but the picture comes from the window around it, which may still show the old drawing or none at all. Up to 1 in 16 runs of all tests on the Macs of GitHub then began with a wrong or black picture. So the script puts a small colored mark into the page with a style of its own, which changes nothing in the document, and looks at the picture of the window until the mark is there. Then it takes the mark away and waits until it is gone. Pictures that were painted before that and still wait are dropped, by stopping and starting the painting. Nothing is sent meanwhile, so the mark never shows. This takes about 40 ms, and after it none of 95 runs on the same Macs failed. The same happens after each navigation. Each of these waits ends after two seconds, which happened in 4 of about 6500, all on a busy Mac. The window itself never changes its size: only the `<webview>` in it does, and the script takes that part of the picture. When the window changed, a canvas that is drawn once was lost for good while the computer was busy, in 47 of 50 runs of a test that drags the size, on Linux, and also on Windows. Painting nothing meanwhile, waiting longer (`--deadline-to-synchronize-surfaces`), drawing it again or changing the window only when the game outgrows it all lost it too. With a window that stays, in none of 492 on Linux and 235 on Windows. Its empty part still costs: without a graphics card, a window of 4096×4096 gave 13 to 22 pictures a second on Linux and 22 to 38 on Windows, and one of 2048×2048 at least 59. So it is 2048×2048 on every system, and the picture of a larger page is made smaller, which a large window on a Retina screen can show. On macOS, where the picture stays on the graphics card, 4096 kept 60 pictures a second too. Nothing is painted until the game has its new size, so the last picture stays until then. On Windows a new window is cut to the screen, and only a size that is set afterwards may be larger (tried with Electron 45.8.3 on a 1024×768 screen).
- **Its sandbox on Ubuntu.** Since 23.10, Ubuntu lets only programs with an AppArmor profile use the user namespaces that the sandbox of Chromium needs. Electron then stops at its start. Canopy never starts it with `--no-sandbox`. The `.deb` installs a small profile for `~/.canopy/browsers`, as Chrome does for itself, and removes it again. The archive has the same file, and `docs/install.md` says where to put it (tried on Ubuntu 24.04).
- **The display may be off.** About 20 seconds after the display of a Mac turns off, the browser hides the page and the game stands still, also for someone who plays it from another device. The flags against throttling do not help. `Emulation.setFocusEmulationEnabled` does (tried with Edge 159). Canopy waits until the browser has done this before it opens the page. Otherwise the page crashed in about 1 of 40 starts on a slow computer with Linux, and in none of 499 since.
- **No ports.** Canopy controls the browser over two pipes in its DevTools protocol. They are files 3 and 4 of the browser, and on Windows two handles it is told with `--remote-debugging-io-pipes`. A debugging port would let every program on the computer control the page. The page asks for its files at `http://game.canopy.localhost`, and Canopy answers these requests itself, only from the game's folder. When Canopy is gone, the pipes close and the browser ends too.
- **One exception, for the picture.** The DevTools protocol can only send pictures as JPEG or PNG, one text message each. So the script that Canopy runs in Electron (`Runner/main.js`) sends the raw pictures over a connection on the same computer. That is a port, but it listens only on 127.0.0.1, only while the game is open, under a random number, and takes one connection that starts with a secret of 32 random bytes. Commands for the size and for pausing go back the same way. A program that knew the secret could show a wrong picture, and nothing else.
- **Size.** A chosen size is the size of the page. Each of its pixels is drawn as one or two, whichever looks sharp in the window. The hidden window is as large as the picture, and its zoom is the scale. `Emulation.setDeviceMetricsOverride` changes the page but not the picture. Electron remembers the zoom of an address and would start the next game with it, so the script removes that file first.
- **Picture on macOS.** It stays on the graphics card. Electron shares each picture as an `IOSurface` (`useSharedTexture`), but only inside its own process. A small module in Electron, `Runner/pictures.node`, copies it on the graphics card into one of three surfaces of its own, which it gave to Canopy through a mach port. From there on it is the same way as with Unity: `GameLink`, `GameView`, and for other devices the media hardware of Apple. When nobody takes the surfaces for 30 pictures, the browser stops drawing until somebody does. The module is Objective-C++ on Node-API, which is the same in every version of Electron. `Native/build.sh` builds it, and the result is in the repository like the plugin for Unity.
- **Picture on Windows and Linux.** `IEngine.GetStream` returns an `IGameStream`: pictures in the shared format, of which only the newest waits. Electron gives each new picture as BGRA, up to 60 a second, and the script sends the next one only after Canopy has taken the last. Canopy turns it into NV12 with BT.601, in 1.8 ms for 1178×2556 on an M2 Pro. Electron can share its picture there too, as a D3D11 texture or a dmabuf. That needs real graphics cards to try and is not done yet.
- **Input** goes through the DevTools protocol to the page of the game on every system.
- **Cost.** The same WebGL game at 60 pictures a second on an M2 Pro, in percent of one core, browser and Canopy: at 1600×1200 47 and 1 with the picture on the graphics card, 54 and 21 as NV12, and 59 and 12 before with Edge. At 1178×2556 48 and 1, 59 and 26, and 62 and 15.
- **Changes.** The page reloads 0.3 seconds after the last changed file. Canopy runs no build step, so a page that needs one, such as Vite, does not work yet.
- **Dialogs.** `alert` and `confirm` stop the page where nobody sees them, so they are an `EngineResult.Question`.
- **The agent** reads the page's console and errors in `engine.log`. It cannot see or click the page yet (Q12).

**Size of the picture.** Canopy runs a small script through `unity command eval` that calls `PlayModeWindow.SetCustomRenderingResolution`. Checked in Unity: it takes about 1 s, also works while the game runs, and keeps changing one entry named "Canopy" instead of adding one per size. An Editor that compiles takes no commands, so Canopy tries for a minute, and again whenever Unity opens. With "Automatic" Unity gets the pixels of the view a moment after the user stops dragging. Until then the picture is scaled.

### 5.3 Godot

`GodotEngine` runs a folder with a `project.godot`. Checked with Godot 4.6 and 4.8 on macOS and 4.8 on Windows and Linux, GDScript and C#, with the Forward+ and the Compatibility renderer.

- **The game, not the editor.** The agent edits scenes and scripts as text, and the game needs no editor to run. So Canopy starts Godot with the project, and an editor the user has open is not affected. Nothing is added to the project.
- **Without a window.** `--headless` draws nothing. Since 4.5 the editor on macOS shows a game inside its own window, with `--embedded`, and Canopy uses the same: the game draws, but has no window and no icon in the Dock. It takes Canopy for the debugger, over a Unix socket only the user can open (`--remote-debug unix://`, no port).
- **Out of sight on Windows and Linux.** There `--embedded` does not exist, so the game has a window that nobody sees. `--wid` makes it belong to an invisible window of Canopy: without a frame, not in the taskbar, and allowed to start far off the screen, where Godot puts no other window. The runner sends the handle of the window, and Canopy hides it with the functions of the system and gives it the size of the view, which the game itself may not change any more. Godot goes on drawing in a hidden window. On Linux a window manager would first bring the window onto the screen and give it the keyboard. Canopy sees the window before it is shown and marks it with override redirect, which window managers leave alone. Godot runs over X11 there, on a Wayland desktop through XWayland, because Wayland lets no program touch the window of another. A game that captures the mouse would move the real one. The runner tells Canopy, which puts it back.
- **Ports on Windows.** Godot has no Unix sockets there, so both connections are ports of 127.0.0.1, open only while a game runs. The first thing on each must be a secret that only this game got, in an environment variable that the runner removes. Canopy sends nothing, and reads nothing else, before that. Linux checks the secret too.
- **Finding Godot.** On macOS in the Applications folders, then `godot` in the `PATH`. Elsewhere there is no usual place, so Canopy first takes the one that last had the project open, which Godot writes into the project, then `godot` in the `PATH`, then looks in Downloads and other likely folders. A Godot inside the project or on another computer is never taken.
- **Picture and input.** Canopy starts the game with a script of its own, `runner.gd`, that loads the main scene. It turns the picture into the shared format on the GPU, with a compute shader, reads it back without waiting, and sends it over a second connection from a thread of its own, where only the newest one waits and one that did not change is left out. The Compatibility renderer has no compute shaders. There a canvas shader draws the format into a small picture, and reading it back has to wait. The debugger connection is too slow for pictures: its thread sleeps for 7 ms at a time, which gave 35 to 52 a second. Now all 60 arrive, in a window of 1400×850 as in one of 2600×1500. Autoloads work as usual. The main loop is the script, so a project with a main loop of its own does not work.
- **Order of input.** Godot's debugger reads messages from inside a script every 2048 lines. A message can then be handled in the middle of the one before, which turns the order around. So every message has a number, and the runner applies them in order once a frame.
- **Changes.** One second after the last changed file Canopy runs `--import`, about 2 s, and starts the game again. The old one stays on screen until then. What Godot writes itself does not count as a change.
- **C#.** Needs the .NET edition. Canopy runs `dotnet build` first. Godot's own `--build-solutions` hides the errors, and any start of its editor silently moves an old `.csproj` to a newer .NET, so nothing is imported before the build works.
- **When it ends.** The game's own "Quit", or a crash, is a question with "Run again", and with "Ask to fix it" for a crash. A file that changes also starts it again.
- **When Canopy is gone.** Canopy sends a sign of life every second, and the game ends after 10 seconds without one.
- **Saves.** `user://` is the one the user's own runs of the game use.
- **Limits.** Windows and Linux were tried without a graphics card and without a person in front, on the machines of GitHub. The first run after an import draws slowly while shaders compile. An SVG icon, which new projects have, shows as Godot's.

---

## 6. Game view on the desktop

### macOS

1. At end of frame, `ScreenCapture.CaptureScreenshotIntoRenderTexture` captures the Game view, including overlay UI.
2. A native plugin submits Unity's command buffer, then copies the capture into one of three IOSurfaces on the same queue. Encoding into Unity's own buffer crashes the Editor when an encoder is open.
3. When the GPU is done, the plugin sends "frame ready" over a Unix socket.
4. The app shows the surface with Avalonia's `CompositionDrawingSurface` and returns the slot. If no slot is free, the frame is skipped and Unity never waits.

The surfaces cross the process boundary as **Mach ports**. `kIOSurfaceIsGlobal` lookup by id fails on macOS 15 and would have let any local process read the game.

Details that matter to anyone writing an engine package:

- **Socket:** each tab listens on `~/.canopy/projects/<key>/game.sock`, in a directory only the user can open, and takes surfaces on the Mach service `com.grovegames.canopy.surfaces.<key>`. The game connects, and may come before or after Canopy. A tab serves one game at a time.
- **Handshake:** Canopy first drops surfaces left by an earlier game, then sends `Welcome`. Only then may the game send its surfaces.
- **Messages:** 24 bytes each, in both directions: a kind, three `uint` and two `float`. A new size means three new surfaces.
- **Hidden tabs:** Canopy keeps the frames it gets, so the game runs out of free surfaces and stops copying. It keeps running.
- **Input:** pointer positions are 0 to 1 from the top left. Keys are USB HID usages, which describe the physical key and belong to no engine.

In Unity, input goes into a virtual Input System mouse and keyboard before the input update, so the same frame sees it. Positions are mapped with the captured frame's size, not `Screen.width`, which is wrong at that point in the Editor. While Canopy is connected, the package turns vertical sync off and limits the game to 60 FPS unless it sets its own limit. The Game view ignores vertical sync and would otherwise render hundreds of frames a second.

Not covered: the old Input Manager, games that read only touches, and typing into text fields.

### Windows and Linux

The game view shows pictures in the shared format, from every engine (`StreamGameView`). A shared handle of the graphics card, as on macOS, would save the way through memory. On Windows that would be a D3D11 handle with a keyed mutex, which Avalonia also imports. Not built, and worth it only if the pictures turn out too slow on real computers.

---

## 7. Agent chat

`IAgent` checks the sign-in, signs in and starts a session. `IAgentSession` takes messages and answers, and gives a bounded stream of `AgentEvent`s: text, the current activity, a permission request, the end of a turn.

**What the user sees:** their messages, the agent's replies, one line for what it is doing now, and a card when it needs permission. Tool output, costs and session details stay hidden. A permission card shows everything it approves: the whole command, or the file with its new content.

**Speed.** The chat is drawn by the thread that also draws the game, which has 16.7 ms for a frame. So a reply that is being written changes only its last block, and long code only its last 40 lines. With 300 lines of code a new word took 8.0 ms before and 1.4 ms after (`sandbox/DotnetBenchmark`, M2 Pro). A frame of an HTML game takes 0.06 ms to receive, without allocating.

**Options and commands.** `GetFeaturesAsync` gives what the user can choose about an agent as a list of options with choices, and its commands. Both have the shape they have in the Agent Client Protocol, and the UI shows it without knowing what a model is. Only the option with the id `mode` has a place of its own. To apply a choice, Canopy ends the session and continues the conversation in a new one with other settings. Every agent that can continue a conversation can do this. What the user allowed with "Always allow" for the session is asked again after that. An agent can also change an option itself (`SettingChanged`), and then its session goes on.

A command goes to the agent as the text of the message, and `@path` too, because that is how the CLIs and the protocol do it. Canopy finds the files itself, with `git ls-files`, so ignored ones are left out.

**Modes.** How often an agent asks is the user's choice, with a button in the message box, and all agents use the same names for it. Each agent decides by its own rules what a mode covers.

| Name         | Claude        | Codex             | Antigravity    | Grok          |
| ------------ | ------------- | ----------------- | -------------- | ------------- |
| Ask first    | `manual`      | `read-only`       | `default`      | `default`     |
| Accept edits | `acceptEdits` | `workspace-write` | `accept-edits` | `acceptEdits` |
| Auto         | `auto`        | `agent`           | none           | `auto`        |
| Plan first   | `plan`        | none              | `plan`         | not offered   |

The choice is kept per project and agent. Until there is one, the agent works as the user set it up outside Canopy. In Auto the agent checks each action itself and asks about what looks risky. The mode that turns all checks off is never offered, and Canopy answers no permission itself. Offering Accept edits and Auto to everyone replaces an earlier rule, which showed them only when the settings of the user already had them: the settings of Claude do not hold the mode of its desktop app, so people were asked much more often than they were used to, and got used to pressing Allow.

Grok lists no such modes over the protocol. It takes one when it starts, `grok --permission-mode <mode> agent stdio` (`ModeFlag`), and every change of an option starts the agent again anyway. Checked with Grok 2.0.30 and Claude 2.1.358 against a local mock API, also for changing the mode of a chat that goes on. Grok keeps plan mode when a chat continues, so that one is not offered. The names for Codex and Antigravity come from their recorded lists of modes.

**Files.** `SendAsync` takes the message and the paths of its files, and each agent names them in its own way. A device can only name files it has sent. They are copied to `~/.canopy/projects/<key>/files`, each in a folder of its own with a cleaned name, and stay there.

### Claude

Canopy starts the `claude` program the user installed, unmodified. Verified on 2.1.358 by driving the real CLI against a local mock API:

- `auth status` prints JSON with `loggedIn`. A broken installation prints plain text. The chat then says that Claude is installed but does not start, because "not installed" would send the user looking in the wrong place.
- `auth login --claudeai` or `--console` works without a terminal. The CLI opens the browser and keeps the credentials, so **Canopy never sees them**.
- `-p --input-format stream-json --output-format stream-json --verbose --include-partial-messages` is the chat. `--permission-prompt-tool stdio`, which `--help` does not explain, sends each permission request as a `can_use_tool` control request and waits for the answer.
- A message written during a turn is read after the next tool, in the same turn. With `--replay-user-messages` the CLI repeats it when it reads it, with the `uuid` that Canopy gave it, and `cancel_async_message` takes it back until then. If the turn ends first, the CLI goes on with it by itself in another turn. Canopy uses this only when `init` lists the capability `msg_lifecycle_v1`.
- `permission_suggestions` sent back as `updatedPermissions` is "Always allow". For a file it switches the chat to Accept edits, which the menu then shows and Canopy remembers.
- Auto is offered when the CLI says the model supports it (`supportsAutoMode`). It can still be refused, without an error: with Haiku and a key, or with `disableAutoMode` in the settings, the chat starts in the default mode. Canopy compares the mode of the first `init` with the chosen one, changes the menu and says so.
- A signed-out session answers with `error: authentication_failed`, which leads back to the sign-in screen.
- `AskUserQuestion` is turned off, so the agent asks in plain text.
- `ListAgents`, `ReportFindings`, `ScheduleWakeup` and `Workflow` are turned off too. Canopy has nothing that shows or starts them, and their descriptions were 3,800 of the 12,650 tokens that Claude Code 2.1.358 sends before the first word (estimated from the size of the request to a mock API). A name that a version does not know is ignored.
- An `initialize` control request answers with the models, their effort levels, the commands and the permission mode of the user's settings, without a message to the model. Canopy lists only the built-in commands that make sense in a chat, but others work when typed. `--resume` accepts another `--model` and `--effort`.
- `@"/path/with spaces.png"` in a message makes the CLI read the file right away, images too. A path alone outside the project makes it ask for permission first.
- In plan mode the agent asks through `ExitPlanMode`, whose input has the plan. After a yes the CLI reports the mode it returns to. A resumed conversation keeps plan mode, so leaving it takes `--permission-mode manual`.
- The user's own permission settings apply until they choose a mode in the chat.
- A `get_usage` control request with `skip_behaviors` answers with what is used of the plan, without a message to the model. Canopy asks when a chat opens and after each turn. The Agent SDK marks it as experimental, so an answer that Canopy does not understand only means no ring. `rate_limits_available` is false without a subscription, and `rate_limits` is null when the CLI could not read them, which keeps what was known. The limits themselves were not seen from a real account: the fields follow the types of the Agent SDK 0.3.358.

When an agent is missing, one click runs the installer of its maker (`InstallCommand`), the same command the user could paste into a terminal. Canopy ships no agent and chooses no version. For Claude, Antigravity and Grok it is their own installer. They need no Node.js, while npm 12 skips the scripts that the packages of Claude and Grok run. They put the agent into `~/.local/bin`, which is not always in the `PATH`, so Canopy looks there first. Codex needs `codex-acp`, which comes from npm only. It goes into `~/.local` too, because the folder of npm often belongs to the administrator. Without Node.js the chat says that it is needed first. On Windows Canopy reads the `PATH` of the user again, because an installer changes it while Canopy runs.

An app opened from Finder has a bare `PATH`, so Canopy asks the user's login shell for theirs. `CANOPY_CLAUDE` points to another program, for tests.

**Terms:** a product may run Claude Code if the binary is unmodified, no way to sign in is taken away, and every user signs in with their own account, a Claude subscription included, through Anthropic's own flow ([Anthropic's page](https://code.claude.com/docs/en/legal-and-compliance), read on 2026-12-27). Canopy works that way. The same page wants the maker of the product to accept the Commercial Terms, and allows the name Claude Code only in plain text and the logo only with permission.

### Other agents

Codex, Antigravity and Grok share one client for the [Agent Client Protocol](https://agentclientprotocol.com): JSON-RPC over stdio, in `Agents/Acp/`. What tells them apart is an `AcpAgentInfo`: a name, a drawing, a command, how to install it, how to sign in and what Canopy must not offer. Another ACP agent is another one of these.

| Agent       | Command                                           | Signs in with  | Never offered                               |
| ----------- | ------------------------------------------------- | -------------- | ------------------------------------------- |
| Codex       | `codex-acp`, an adapter that brings its own Codex | ChatGPT        | Mode `agent-full-access`, command `/logout` |
| Antigravity | `agy acp`                                         | Google account | Nothing, it lists none                      |
| Grok        | `grok agent stdio`                                | Grok account   | Command `/always-approve`                   |

Antigravity is the one from Google. Gemini CLI was here first, but since June 2026 it only takes company licenses and paid API keys.

Checked with `codex-acp` 2.18.0 (Codex 0.180.0) and Antigravity CLI 1.6.2 against a local mock API: status, options, commands, a file, an edit after asking, stopping while it asks, continuing, a lost conversation. Grok 1.0.116 was checked up to choosing a model, because it always talked to its own server. Grok 2.0.30 takes another one (`GROK_AGENT_HOST_MODEL_ENDPOINT`), and with that a message, continuing and a conversation open elsewhere were checked too. **Not checked: signing in, and a real model behind any of them.**

- **Signed in or not** shows only when a conversation starts: `session/new` then fails with `-32000`. The same try tells what the agent offers, so it is made once per folder and model, and closed again.
- **A lost conversation** is an error of its own, but Antigravity says only on `session/load` that it is gone, and on `session/resume` that it could not read it. So Canopy loads when resuming fails for a reason it does not know.
- **Options** come as `configOptions` from newer agents and as `models` and `modes` from older ones, such as Gemini CLI. Both become the same list.
- **What Canopy tells the agent about the engine** goes into `systemPrompt` where the agent takes it (Codex), and before the first message elsewhere. It waits when that message is a command.
- **Continuing** uses `session/resume`, or `session/load`, which repeats everything and is ignored. A lost conversation is error `-32002`.
- **A permission** can come without the change it is about: Codex shows it once, before it asks. Canopy remembers it, so the user sees what they allow.
- **A conversation open elsewhere.** Codex and Grok let one program at a time use a conversation. Codex locks `~/.codex/thread-writer-locks/<id>.lock` for it, Grok `~/.grok/agent-host/session-leases/<id>.lock`. The ChatGPT app keeps that lock while it runs, even without a window. Canopy finds who has the file open (`lsof` on macOS, `/proc` on Linux, the Restart Manager on Windows), names the app the user knows and asks: close it and send the message again, try again, or not now. It asks an app to quit as the Dock does and never forces it. A terminal keeps running, only the agent in it stops. The question knows no agent: an `AcpAgentInfo` says where the files of its chats are (`ChatDirectory`, `ChatExtension`) and what its error says (`LockError`). On Windows an app is closed through its window, and an agent without one is ended, because nothing can ask it. On Linux only the agent is closed, not the app around it. Claude Code (2.1.358) and Antigravity (1.6.2) open the same conversation twice without an error: both programs go on, and later the agent remembers only the messages of one. So for these (`LocksChats` is false) Canopy looks before every message, and the user can also continue anyway, which it remembers for that program until the chat changes. Antigravity keeps `~/.gemini/antigravity-cli/conversations/<id>.db` open, and Claude Code writes `~/.claude/sessions/<pid>.json` with the id of the chat. Another program can also write and close between two messages of Canopy. Neither agent writes to the files of a chat after its answer, so when they changed since then, Canopy resumes the chat before it sends, and the agent knows those messages too.
- **A message during the work** is not part of the protocol, so each agent has its own way. All of it was tried through Canopy with the real programs and a mock API.
    - Codex says `_meta.steering.supported` in its greeting and takes it with `_session/steering`. It is part of the turn at once and cannot be taken back.
    - Grok takes it with `_x.ai/interject`, text only, says with `steer_settled` when it was read, and gives it back with `_x.ai/interject/withdraw`. If the turn ends first, Grok goes on in turns of its own (`remote-turn-…`). Canopy shows them as the same work, until `_x.ai/queue/changed` says that nothing runs or waits.
    - Antigravity has none that we found, so Canopy keeps the message until the turn is done.
- **What is used** comes from `quota/status`, an unstable part of the protocol, when the greeting has the capability `quota`. Of these agents only `codex-acp` has it, from a version that knows it (checked in 2.18.0), and it sends `quota/status_update` by itself after a change. A meter without a share, such as a balance of credits, is not shown. The fields were read in its source, not tried with a real account. Antigravity and Grok tell nothing over the protocol, so they have no ring, and Canopy does not read their private services.
- What is used belongs to the account, not to a chat, so each agent keeps it once (`AgentUsage`) and every tab shows the same.
- **Closing.** `codex-acp` does not leave when its input ends. `session/close` comes first, and then it is stopped after 200 ms.
- Canopy offers no file or terminal access of its own to the agent, so the agent uses its tools and asks as it always does.

**Which agent.** A chat belongs to one agent, because only that agent remembers it. Its id is in `chat.jsonl`. So the agent is chosen when a chat starts: a new project opens with that question, and "New chat" leads to the same place. With only one agent installed nothing is asked, but "Choose another agent" then offers all of them, also those that are not installed. With none, every agent is shown and can be installed. They are listed by name and all look alike, because Canopy recommends none. The choices about an agent are kept per project and agent.

---

## 8. Mobile

### Layout

- The first page lists the tabs of one computer, whose name is on top. A tap on the name brings up all computers with their state, "Connect to another computer", and a way to remove one. It is the picker of the desktop: what is opened from the list is always on the computer whose list it was. The last choice is remembered, and an orange dot next to the name says that another computer needs an answer.
- The way in is always the same: the list, a chat, the game of that chat. A tap on a row opens its chat. A line above the message box says whether the game runs or its engine asks something, and leads to it. The page of the game has the name of its chat on top, and says there when the agent needs an answer. Nothing else switches between chats and games, because it would not be clear whose game it shows.
- A button at the top left leads one step back. So do the back key of Android and a swipe to the right, except in the game, where that touch belongs to the game.
- What the user does often is at the bottom, where the thumb is: the message box, permission requests, and the sheets. Questions close the keyboard, so that it does not cover their buttons.
- "Rename" opens in the middle of what the keyboard leaves free, with the name in it. "Save" waits for another name. On a computer the name is changed in the tab itself, and a phone has no tabs to do that in.
- Text, cards, questions and wide buttons of every page and sheet start 20 points from the edge. Round buttons, the message box and menus stay 12 away from it. Buttons below each other are 8 apart, and what is at the bottom ends at the same height everywhere, 12 points into the area of the home indicator on an iPhone.
- Icons are drawn as lines with round ends, never typed as a letter such as ✕ or ▾: a letter comes from whatever font has it, so it looks different on each system and does not match the others.
- Text is larger than on a computer. Lists of games and chats, which change all the time, are plain rows. A group that stays the same, such as the settings, is one card with a line between its rows. On a computer the settings have a menu with icons at the left and rows with a line between them, without cards: a wide window does not need them to hold a group together. A row says what the tab does now, and a dot at its end is green while the agent works and orange when it needs an answer.
- Before the first message to an agent goes out, the phone asks whether messages may go to its maker, once for each agent, and remembers it (`AgentConsent`). The App Store wants this (5.1.2), and a phone is where someone writes who did not set the agent up. A computer does not ask, because there the user installed the agent and signed in. The example does not ask, because nothing leaves the device. The privacy text opens from that question.
- A button at the top right of the first page opens the settings: the privacy text, help, source code and licenses, then the agents that may get messages, each with "Stop allowing", and the version. The agents come after the links because hardly anyone changes them, and a note says that the computers stay connected, because people read it as cutting the connection. There are no links of that kind anywhere else.
- The chat fades out under the header and above the message box, so a line is never cut in half. What the agent does and the way to the game share one line. On an iPhone the message box reaches 12 points into the area of the home indicator.
- The message box is one line until the user writes, then a second line has the options of the agent. Opening a chat does not open the keyboard. Return starts a new line, and sending closes the keyboard so that the reply is visible.
- From 640 × 480 points on, a tablet or an open foldable shows game and chat together, like a computer.
- Without a computer the first page is the forest of the logo with one sentence and two buttons. How to connect is not there but in the sheet behind **Connect to your computer**, as three steps, because only who wants to connect needs them. The first step is where to get Canopy for the computer. A scanned code skips the steps.
- The front leaves of that forest are darker than in the logo, so that the clock of the phone stays readable on them.
- The button that goes to the end of the chat stops a fling first, then scrolls there quickly, through everything between (`ChatScroller`). Avalonia ends a fling only when a finger touches the list itself, so the list used to run back up. A finger or the wheel stops the glide.
- Past either end, the chat stretches under the finger and springs back, and a fling that reaches an end bounces. Avalonia has no such thing, and its recognizer ignores a finger that pulls outwards at an end. It does so only when it knows the offset, so `ChatScroller` puts in one that does not.
- The chat draws up to 120 pictures a second on an iPhone with such a screen. Without `CADisableMinimumFrameDurationOnPhone` in `Info.plist`, iOS holds every app at 60. A list that reuses its rows would not scroll better: a step takes 1 ms with 10 messages and with 1000 (headless on a Mac).
- What was slow is breaking the lines of every message again, each time the chat gets another width, and building them all when a chat opens. `MessagesPanel` does that at once only for the messages in and near the view. The others keep their last size and follow in steps of 4 ms while nothing else happens, and the view stays at the message it shows. In a chat of 1000 messages, opening went from 894 to 51 ms and a step of a resize from 491 to 5 ms. Older messages start as a `LateMessage`, which only guesses its height.
- A finger on the text of the chat scrolls and never selects (`ChatText`). Holding it selects the whole paragraph or code block and offers Copy. A mouse selects as usual.
- Holding a message of the user, or a right click on it, offers Copy and **Edit**, and on a phone **Select text**, which makes the bubble a text box that cannot be changed, so that a part of it can be selected. Holding alone selects nothing here. Edit puts its text into the message box, after what is there, without the files, to send it as a new message. It does not change the chat: the agents have no common way to take back what they already read.
- **Try an example** is a small game on the phone itself (`App/Examples`), with a chat whose answers are prepared. It says so in its first message, and nothing leaves the device. It uses the same pages as a real tab, because it is one more `IWorkspaces`. It is for people who look before they install something, and for the reviewers of the stores, who have no computer with Canopy.
- The camera of the phone opens the QR code of the computer. That fills in the connect page, and the user still taps Connect.
- When the app leaves the screen it stops asking for frames. After more than 10 seconds away it connects again, because the system may have cut the connection without telling. That time is taken from the clock on the wall, because the clock that .NET measures with stands still while a phone sleeps.
- **While something is not there yet**, the interface keeps what it has and says in place what is missing. It never covers a chat or the list with a page to wait on, and the logo is not a sign for waiting.
    - A connection that is back within a second shows nothing. After that it says "Reconnecting…" with a turning ring, and after 10 seconds that there is no connection, with "Try again". In a chat this is the line above the message box that also says what the agent does: it is where one looks before writing, near the thumb, and nothing moves. The game says it in its place. In the list of tabs (`ConnectionBar`) it stands below the name of the computer and says what to do as well. The button comes last, on a line of its own, after what happened and what to do. The desktop does the same for another computer.
    - What the user started and what takes longer than a second gets a turning ring or a word where it was started (the style class `late`): the game that opens in the list, a file on its way, "Sending…", the list of earlier chats, the switch for other devices, and quitting while engines close. Shorter waits show nothing, because a sign that flashes reads as a fault.
    - A tap is answered at once, also when the computer is far away: "Allow" can be pressed once, "Stop" says "Stopping…" but can be pressed again, and an earlier chat that opens has the ring.
    - A message that did not arrive goes back into the message box, before what was written since. A message is sent when its files are there, so the send button is off until then.
    - Until then the chats it knows can be opened and read, and a message can be written. What needs the computer is off: sending, answering, the menu, opening a game. The last known state of an agent is not shown, because it may have changed.
    - Removing a computer is in the list of computers, where it is a choice, not next to a problem. Only a computer that removed this device offers it itself.
    - Closing a tab on a phone leads back to the list at once. The tab says "Closing…" there until it is gone, or "Needs an answer" when the engine asks something first.
    - A notice about something that Canopy is doing (`WorkspaceNotice.IsWorking`), such as opening an engine or installing an agent, has the ring too, so that it can be told from one that waits for the user.
- **A control posts to its own `Dispatcher`**, never to `Dispatcher.UIThread`. Work from another thread that comes late, such as a timer, then cannot reach the next application. In the tests every test has its own.
- While the app starts, the system shows the icon of the app and the app follows with its first frame. Nothing is added to the start. On Android a view with that picture covers the window until the first frame of Avalonia is drawn, because its surface is black before that. The picture is small enough for the circle that Android cuts it to.
- A tab that closes says so until it is gone. The computer sends "Closing…" to the end and never offers to open the engine of a tab that is about to go. Only an engine that closed for a quit that did not happen can be opened again. After closing, the phone shows its list and does not go to the next tab, because showing a tab starts its engine.

### Building

| App     | Needs                                                                                      |
| ------- | ------------------------------------------------------------------------------------------ |
| iOS     | `dotnet workload install ios` and the Xcode version that it names (27.3 for .NET 11.0.101) |
| Android | `dotnet workload install android`, the Android SDK with API 37, and JDK 21                 |

With an older Xcode the simulator build still works, with `-p:ValidateXcodeVersion=false -p:MtouchLink=SdkOnly -p:Registrar=dynamic -p:MtouchExtraArgs=--registrar:dynamic`. A device build needs that Xcode: Native AOT only works with the default registrar, which fails when the SDK of iOS lacks newer types (tried with Xcode 16.4 and 26.6). The release runs on GitHub's `xcode-27` machines, and `build-dotnet` of `grovegs/actions` builds and signs it.

Native AOT makes the iPhone app 30 MB instead of 53, and 13 instead of 18 as a download. Before, it ran on CoreCLR with code compiled in advance. Apps built with the SDK of iOS 27 must use scenes, or they crash at launch there, so `Info.plist` has a scene manifest. Avalonia brings the rest. Android stays on CoreCLR, at 24 MB for one architecture: with .NET 11.0.1 its Native AOT build ends with an error of the compiler, "The Writer is closed or in error state".

- An app that Android starts while the screen is off draws only a part of its first frame until the first touch (emulator, API 35). Drawing again on return did not help. Locking and unlocking while it runs works.
- Android reports its insets unscaled before the window has its size, so they are read again after a resize. When it replaces the window, it tells that the old one left but not that the new one came.
- Both simulators showed an HTML game from a Mac at 60 FPS (iPhone 16 Pro, and Android as a phone and as a tablet). Android was not tried on a real device.

### Connection

- Transport: one WebSocket to the desktop Host, carrying chat events, input and video.
- Video: **H.264** between all devices. macOS and iOS use the media hardware of Apple, Android its own decoder (`libmediandk.so`), Windows and Linux the graphics card to encode, and OpenH264 for the rest. A device says in its first message that it takes video. Without video there is no picture: the tab says why, and the chat works as always. That is the case with an older Canopy, and on a computer that could not get OpenH264 or where the user turned it off.
- OpenH264 2.7.0 comes from Cisco on the first connection (about 0.6 MB, checked by hash, into `~/.canopy/video`), because only then does Cisco pay for the H.264 license. It also asks for its notice and for a way to turn it off, which are in Settings. The file is packed with bzip2, which neither .NET nor Windows can read, so Host has a small reader for it.
- **The graphics card encodes first.** `VideoEncoder` gives every size an `IVideoSession`: the encoder of the graphics card, and OpenH264 where there is none, where it does not take the size, or as soon as it does not deliver a picture within two seconds. Windows has Media Foundation, which every maker (Intel, AMD, NVIDIA, Qualcomm) brings an encoder for. Linux has GStreamer, which hides VA-API (Intel, AMD) and NVENC (NVIDIA) behind one interface that does not change between versions, unlike theirs. It is not needed to run Canopy, and the encoders are in `gstreamer1.0-plugins-bad`, which the `.deb` recommends. The switch in Settings turns both kinds off.
- **One form for all.** Makers write the stream differently: other marks between the parts, extra parts, and often nothing about colors and order. `EncodedPicture` brings each to the same form. It writes the end of the sequence parameters itself: the colors of Canopy, and that no picture comes out of order, without which some decoders hold pictures back.
- OpenH264 stays for the other computers: it needs no graphics card or driver, some editions of Windows have no Media Foundation, and it can be tried on every machine, macOS included. Decoding on Windows and Linux is always OpenH264, because one picture takes it only about 4 ms.
- The machines of GitHub have no graphics card. There the tests take the same way with the encoders the systems have for the processor (that of Microsoft, and x264 in GStreamer). Real cards are not tried yet, nor is the part of Media Foundation that only they use, where the encoder says by events when it wants or has a picture.
- OpenH264 keeps the first picture of a Mac back, because that stream would be allowed to change the order of its pictures. Host asks for it at once, as Canopy never changes the order.
- A Unity game goes from its GPU texture straight into the encoder. The texture is copied first (2 ms), so Unity gets it back at once. The pictures of Godot and HTML games are already in the format an encoder takes. Each device has its own encoder, which works on two frames at once.
- Every picture is tagged with its colors (BT.601). Untagged, macOS guesses by the size of the picture and changes its mind after the first frame.
- A picture becomes H.264 right before it leaves. A frame that does not fit is left out before it is encoded, so the ones after it never miss it. A frame that needs no others comes only at the start, after a new size, and when the device asks for one because it lost its decoder.
- Host measures how long frames take to arrive. When they take longer than the shortest time, the connection is full, and the bit rate goes down (1 to 20 Mbit/s). As many frames may be on their way as the distance needs, so a long connection keeps 60 a second.
- A slow client gets fewer frames. It never slows the desktop or the engine.
- Nothing waits in a queue for a slow device. Host remembers what the device knows, and sends the newest state when the connection is free. A reply that is being written sends only what was added.
- After a lost connection the device gets everything again, and the tab it had open stays open.
- Input is checked before it reaches an engine: known kinds, finite numbers and a limited size.
- A Unity game is encoded by the Mac's media hardware, and only while a device watches it.

---

## 9. Security

- The Host listens on nothing until the user turns on remote access.
- Every remote connection is authenticated before any message is handled. There is no anonymous mode, not even on the local network.
- Each Canopy has its own key and a self-signed certificate, made on first use and readable by the user only. A device is recognized by its key, not by an address or a password.
- The pairing link, also shown as a QR code, carries the addresses, the key fingerprint of the computer and a secret that works once and for 5 minutes. After the secret, the user still has to allow the device. Every device can be removed.
- All traffic is TLS from device to device, with both certificates checked against the known fingerprints, inside a WebSocket. A tunnel therefore sees nothing but encrypted bytes, and Canopy has no cryptography of its own.
- A device tries all known addresses at once and keeps the first one that proves to be the right computer. Some never answer, such as those of a VPN or behind a firewall. With a new link it keeps trying for 20 seconds, because iOS refuses the local network until the user has answered whether Canopy may use it.
- An address on the internet gets half a second less, so on the same network the direct way wins. A connection that is already open does not change its way. The next one does, such as when the app of a phone comes back to the screen.
- With its firewall on, macOS may ask whether Canopy may accept connections. Until the user allows it, only the tunnel gets through.
- On the same network a device connects directly. From outside, Canopy runs `cloudflared` in the background, and the same connection goes through its temporary address. The user needs no account and nobody runs a server. Canopy downloads the version it was tested with when remote access is first turned on, and runs it only if the hash matches.
- The address of the tunnel lasts as long as `cloudflared` runs, so an update, which closes Canopy and opens it again, leaves it running and the new Canopy goes on with it. Quitting Canopy or turning remote access off ends it: a program that stays behind after its app is closed looks like a mistake. After that the address is new. Devices that are connected are told at once, the others learn it when they are next on the same network. Canopy keeps which addresses each device was given, so the list of devices names the ones that do not know the new one yet, and quitting Canopy says it before it happens. A small address book on the internet could close that gap later.
- Canopy reads the address and the state from the status page of `cloudflared` (`127.0.0.1:47811`, `/quicktunnel` and `/ready`), not from its output. It opens a new tunnel only when the program has ended, or after 2 minutes without a connection while Cloudflare itself can be reached. A new address is given out 5 seconds after it is ready, because whoever asks the DNS too early is told for a minute that it does not exist.
- Tried with `cloudflared` 2026.12.2 on macOS over a real tunnel (2026-12-28): pairing from outside, closing and opening Canopy while the tunnel stayed, and turning it off. 93 ms round trip, and 17 frames of 120 KB a second, which is what the home connection could upload (17 Mbit/s). Not tried: a phone on a mobile network, and Windows and Linux.
- The tunnel only carries. Cloudflare offers these addresses for testing and may stop them, so nothing else may depend on it. [iroh](https://docs.iroh.computer) is the likely replacement.
- The local engine socket is readable by the current user only.

---

## 10. Spike results

Apple M2 Pro, macOS 15.4, Avalonia 12.2.2, .NET 11.

| Spike                                                   | Criterion                                              | Result                                                                                                                      |
| ------------------------------------------------------- | ------------------------------------------------------ | --------------------------------------------------------------------------------------------------------------------------- |
| [1. Terminal](../spikes/terminal/README.md)             | Colors, shortcuts, paste, Turkish, resize, long output | Pass                                                                                                                        |
| [2. Game view](../spikes/gameview/README.md), 1920×1080 | 60 FPS                                                 | Pass: 60.0 FPS                                                                                                              |
|                                                         | Tap to response under 100 ms                           | Pass: median 18–20 ms, worst 30 ms, plus up to one display refresh                                                          |
|                                                         | At most 2 ms per Unity frame                           | Pass: +0.08 ms on average                                                                                                   |
|                                                         | With the terminal flooding                             | 60.2 FPS                                                                                                                    |
| [3. Tunnel](../spikes/tunnel/README.md), 60 KB frames   | 30 FPS from the internet                               | Pass: 30.2 FPS, frames 73 ms old, 112 ms round trip. At 60 FPS the connection was full and everything waited up to a second |

An HTML game (420×800 points at 2x) on a Mac with a locked screen:

| Way to show it                                    | Result                                                                                                           |
| ------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------- |
| Web view in the window (WKWebView)                | Stands still, 0 FPS. 60 FPS only with a private WebKit setting, and 35 to 38 pictures a second for other devices |
| Edge without a window, over its DevTools protocol | 60 FPS, and all 60 frames a second arrived as JPEGs of 90 KB, which Canopy no longer uses. It draws with the GPU |

In Canopy's window, with a pane of 764×718 points: 60 FPS shown, the first picture after 0.6 seconds, 6 KB allocated for each frame and 35% of one processor core for Canopy itself, most of it for decoding.

N3b, two Canopy windows in one process over the encrypted connection, with the second one 1000×700 points:

| Game                       | Shown on the second window | Size of a frame | Processor of both windows |
| -------------------------- | -------------------------- | --------------- | ------------------------- |
| HTML game                  | 60 FPS                     | about 120 KB    | 52% of one core           |
| `UnityApplication`, Editor | 60 FPS                     | about 390 KB    | 62% of one core           |

- The Mac encodes a frame of 1170×2532 pixels in 3 to 5 ms.
- 60 such frames a second are 60 to 190 Mbit/s. A slower network shows fewer frames, unless they go as H.264.
- H.264 for the sample HTML game at 780×1400 pixels (2026-12-28): 1.2 to 2 Mbit/s instead of 23, 7.5 ms to turn a JPEG into H.264 and 2.2 ms to decode it. Through a real Cloudflare tunnel over a home connection with 17 Mbit/s up it was 60 frames a second, and 14 as JPEGs.
- H.264 for a real Unity game (1178×2556 pixels, M2 Pro, 2026-12-28): 60 frames a second, 8 to 12 Mbit/s. As JPEGs it would need about 200. Through a real Cloudflare tunnel over 17 Mbit/s up it was 59 frames a second, and 5 as JPEGs. With a JPEG in between and one frame at a time it was only 43, even without a network.
- OpenH264 at the same size (M2 Pro, 4 threads, 2026-12-29): 149 frames a second from JPEG to H.264, 9 ms each, and 4.3 ms to decode one and turn it into a picture. A computer needs about two fifths of that speed for 60. The decoder of Android 15 in the emulator took 7 ms.
- The shared format instead of JPEGs (1178×2556 pixels, M2 Pro, 2026-12-30), in percent of one processor core. A picture has 4.5 MB:

    | Game                     | Pictures a second | Engine or browser | Canopy | Before, with JPEGs          |
    | ------------------------ | ----------------- | ----------------- | ------ | --------------------------- |
    | Godot 4.8, Forward+      | 60                | 56%               | 18%    | 37.5 a second, 122%         |
    | Godot 4.8, Mobile        | 55                | 54%               |        |                             |
    | Godot 4.8, Compatibility | 59                | 86%               |        |                             |
    | HTML game, Edge 159      | 60                | 65 to 71%         | 14%    | 121 to 129% for the browser |

    An HTML picture is 11 to 31 ms old when Canopy has it, different in every run. One of Godot is about 40 ms old, and 15 ms with Compatibility. Reading the pictures of the browser on a thread of its own instead of with `async` cut Canopy's part from 41% to 14%.

- .NET's TLS on macOS allocates one copy of everything it carries. Plain TCP allocates nothing, so this is not Canopy's.

N2, the real app with a hidden Unity 6000.7.0f1, a URP project in linear color and 1920×1080:

| Measured                                      | Result                                                                  |
| --------------------------------------------- | ----------------------------------------------------------------------- |
| Frames received and shown                     | 59.6 FPS, longest gap 20 ms                                             |
| Pointer press to the frame that shows it      | Median 12.7 ms, worst 28 ms, plus up to one display refresh             |
| Cost per Unity frame, uncapped (one run)      | 1.465 ms to 1.484 ms on average; about a quarter of the frames are sent |
| Color of a (255, 100, 40) swatch              | (255, 99, 38)                                                           |
| Five size changes, late start, stop and close | Pass                                                                    |

The app allocates about 4 KB for each shown frame, most likely in Avalonia's composition update. `GameLink` itself allocates nothing when sending.

---

## 11. Milestones (proposed)

| #   | Milestone        | Done when                                                                                                                                                                                                                                 |
| --- | ---------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| N0  | Restructure      | **Done.** Host and Desktop build and test green, in the style of `CLAUDE.md`                                                                                                                                                              |
| N1  | Agent chat       | **Done for Claude.** Sign-in, chat, permissions and stop work with the real CLI against a mock API. A real account is not tried yet                                                                                                       |
| N1b | More agents      | **Done** against a mock API: Codex and Antigravity work through one ACP client, and the agent is chosen when a chat starts. Grok is there, but not tried further than its options. No real account was used                               |
| N2  | Game view        | **Done**, with commands run by hand instead of by the agent. A hidden Unity appears by itself when it enters Play mode; spike 2 numbers hold in a URP project, with pointer and keyboard input                                            |
| N2b | Tabs             | **Done**, with the agent replaced by a mock API. Two tabs run the same project side by side; a crashed Unity comes back by itself; closing a tab closes its Unity; tabs and chats survive a restart                                       |
| N2c | HTML games       | Electron without a window, downloaded after a yes                                                                                                                                                                                         | The user's browser: its own icon stops working on macOS while a game runs, and a Mac may have none. A web view in the window: stops when the screen is locked, covers Canopy's own menus, and is hard to send to other devices. Shipping a browser in the app: over 100 MB for everyone, also for those who never open an HTML game |
| N2d | Godot            | **Done**, with small test projects. GDScript and C# games run without a window, take pointer and keyboard, run again after a change, and ask when they stop. A real game is not tried yet                                                 |
| N2e | Tabs as branches | **Done** on one Mac. Every tab has its own branch; closing one leaves no folder behind and it opens again with its work and chat; a new tab of a Unity game opens in about 20 seconds on a Mac when no other tab of it is open            |
| N3a | Pairing          | **Done** between two windows on one Mac; two real computers and Windows are not tried yet. Two Canopys on one network pair with a link and connect with an encrypted, authenticated connection; a removed device is cut off               |
| N3b | Shared tabs      | **Done** between two windows on one Mac; two real computers and Windows are not tried yet. The conversation and the engine of a tab live in Host instead of in the window; a second computer shows and controls all tabs, with JPEG video |
| N3c | From outside     | **Done** on one Mac over a real tunnel; a phone on a mobile network is not tried yet. The same through the tunnel, turned on together with access to this computer                                                                        |
| N4  | Mobile           | iOS and Android apps; acceptance scenario works from a phone                                                                                                                                                                              |
| N5  | H.264, Windows   | **H.264 done** on all systems. Tried on one Mac, in the Android emulator and in the tests on Windows and Linux; not on a real Android phone. Left: D3D11 game view                                                                        |
| N6  | GroveEngine      | Its package connects without any change in Canopy                                                                                                                                                                                         |

---

## 12. Decisions

| Decision            | Chosen                                                                   | Instead of                                                                                                                                                                                              |
| ------------------- | ------------------------------------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Product             | Native .NET desktop app, mobile as remote                                | Phone PWA (v0.1)                                                                                                                                                                                        |
| UI                  | Avalonia 12, free packages                                               | MAUI, a web view                                                                                                                                                                                        |
| Agent               | A chat over the CLI's JSON protocol, behind `IAgent`                     | A terminal (built, then replaced on 2026-12-26): shows logs and needs terminal habits. It is in `archive/terminal`                                                                                      |
| Engine dialogs      | One question type for every engine, shown in the tab                     | A flag or screen per dialog: the UI would have to know Unity. Accepting for the user: rewrites their files                                                                                              |
| Engine control      | Canopy opens and closes the engine with the tab; the agent does the rest | Leaving it all to the agent: closing must work without one. Play and Recompile buttons: a second way to do what the agent does                                                                          |
| HTML games          | The user's browser, without a window                                     | A web view in the window: stops when the screen is locked, covers Canopy's own menus, and is hard to send to other devices. Shipping a browser: over 100 MB, and updates to follow                      |
| Same project twice  | A git worktree managed by Canopy                                         | Two engines on one folder: not possible. A plain copy: no way back into the project                                                                                                                     |
| Tabs and branches   | Every tab on its own branch, its folder removed when it closes           | The first tab in the project itself: two kinds of tabs, and questions about work that is not committed. Copies that stay on the disk: gigabytes for each. Asking at each closing: closing loses nothing |
| Game per tab        | One socket per project folder                                            | One socket and a router: more code and a new message                                                                                                                                                    |
| Host                | Library inside the desktop app                                           | Separate relay executable                                                                                                                                                                               |
| Desktop picture     | Shared GPU texture                                                       | Unity Render Streaming: encodes video to show it on the same machine, and needs a Node sidecar                                                                                                          |
| Surface transfer    | Mach ports                                                               | Global IOSurface ids: fail on macOS 15, and any process could read them                                                                                                                                 |
| Editor              | Hidden, full Editor on macOS; batch mode on Windows and Linux            | Batch mode on macOS: does not render the game                                                                                                                                                           |
| Messages            | A 24-byte struct declared on each side                                   | GroveGames.Serialization and a Protocol project: too much for one fixed struct. Remote messages are JSON, and binary for frames and input, all in Host                                                  |
| Projects            | Two, split further when needed                                           | Six from the start: four would have had nothing forcing them apart                                                                                                                                      |
| Remote connection   | To the whole computer                                                    | To one tab: only one of them could be controlled                                                                                                                                                        |
| Way in from outside | A tunnel Canopy starts by itself                                         | A VPN: one more thing to install. A relay by Grove Games or by each user: a server to run. Port forwarding: fails behind many providers                                                                 |
| Size of the game    | Chosen in Canopy, applied through `IEngine.ResizeAsync`                  | A message to the Unity package: it would need a new package version, and would come only after the game has started                                                                                     |
| Checks and release  | Canopy's own workflows                                                   | The shared package workflow: it publishes libraries, and never builds the app                                                                                                                           |

---

## 13. Open questions

| #   | Question                                                                                                                                                                                                                                                                                                |
| --- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Q2  | Which dialogs does Unity draw itself, or show before the package loads, and do they matter in real projects? Canopy cannot see those.                                                                                                                                                                   |
| Q3  | Does Native AOT work on iOS? On macOS it does: the desktop app publishes with no IL warnings, 34 MB in total. It needs Xcode 27.3 and a device build.                                                                                                                                                   |
| Q6  | Avalonia cannot start while the display is off (`CVDisplayLink` error -6661), so Canopy wakes it and waits. When it turns off later everything goes on: 59 FPS, chat and Unity commands (tested for 20 s). For N3c: nothing keeps the Mac itself awake yet, and with the lid closed Canopy cannot start |
| Q7  | Agents inherit the user's full CLI setup, including connected accounts. Is that acceptable from a phone?                                                                                                                                                                                                |
| Q10 | Do Codex, Antigravity and Grok continue a chat when its folder is at another path? Claude does.                                                                                                                                                                                                         |
| Q12 | How does the agent see and try an HTML game? It has the console only. A picture of the page and input would have to come from Canopy, because the browser takes commands from nobody else.                                                                                                              |
| Q14 | How fast are Unity games on Windows and Linux with a real graphics card, and does Vulkan work? Everything else was tried on machines without one (§5.1).                                                                                                                                                |

---

## 14. Checks and releases

Canopy is an application, so it has its own workflows and takes only the format and test jobs from `grovegs/workflows`.

| Workflow         | Starts                          | Does                                                                                                                   |
| ---------------- | ------------------------------- | ---------------------------------------------------------------------------------------------------------------------- |
| `checks.yml`     | Pull requests, pushes to `main` | Format, tests and the installers. `Checks Passed` is the required check                                                |
| `installers.yml` | Called by the other two         | Native AOT build and installer for each system. An IL warning fails it                                                 |
| `release.yml`    | By hand                         | Development: a `-dev` version as a GitHub pre-release, to test. Production, from `main` only: the release for everyone |

| System       | Installer                                            | Checked in every pull request                                           |
| ------------ | ---------------------------------------------------- | ----------------------------------------------------------------------- |
| macOS, arm64 | `.dmg` to drag `Canopy.app` out of                   | Mounts, the signature is intact, the version is right                   |
| Windows, x64 | Setup program for the current user, no admin         | Installs, Canopy opens its window and stays open, uninstalls            |
| Linux, x64   | `.deb` for Debian and Ubuntu, `.tar.gz` for the rest | The `.deb` installs, Canopy opens its window and stays open, uninstalls |

- Development and Production work as in our games and packages. Both build, sign and tag the same way, so what was tested is what gets released. Only Production becomes the latest release.
- A `-dev` version is an app of its own, as in our games: **Canopy Dev**, `com.grovegames.canopy.dev`, with a DEV badge on the icon (`logo/dev.svg`). It installs next to Canopy. Only the version decides this (`IsDevelopmentVersion`), so there is no setting to forget. Both use `~/.canopy`, because the Unity package looks for the desktop there, so a project is open in only one of them at a time.
- The version comes from the git tags and the commits since the last one. The version in the repository is only for local builds.
- A Development release also builds Canopy Dev for iOS and for Android and sends both to the testers in Firebase App Distribution, as our games do. On iPhone and iPad it runs only on devices in the provisioning profile. A problem there does not hold up the installers.
- A Production release builds Canopy for iOS and sends it to TestFlight. From there it goes to the App Store by hand, because the page and the review need a person. The build tells Apple that Canopy uses only the encryption of the system (`ios-uses-non-exempt-encryption` in `release.yml`), so nobody has to answer that question for each version. Change it if Canopy ever gets cryptography of its own. `PrivacyInfo.xcprivacy` lists the APIs that .NET itself uses and Apple wants named, and says that Canopy collects nothing. A problem with TestFlight does not hold up the release on GitHub.
- It builds the app bundle for Google Play as well and sends it to the internal testing track, from where a person moves it on. Google takes the first bundle of a new app only by hand, so the bundle is also kept with the run for 30 days, and nothing is sent while the repository has no `GOOGLEPLAY_CREDENTIALS`. The key in `ANDROID_KEYSTORE` is the upload key. Google signs what people install.
- The number of the release run is the build number of the mobile apps. Android installs an update only over a lower one.
- `release.yml` signs the macOS installer with Grove Games' Developer ID, has Apple notarize it and attaches the answer, so macOS opens it without a warning. `signed-dmg.sh` does it in a keychain of its own, which is gone afterwards. Pull requests never see the certificate and build unsigned.
- The app needs no entitlements: Native AOT runs under the hardened runtime that Apple asks for.
- The Windows setup is not signed by a known publisher yet, so Windows warns when a downloaded one is opened for the first time.
- On Windows and Linux the tests run too, HTML games in the real Electron and Godot games included. Agents and Unity games are not tried there: Unity needs a license and half an hour, so it was tried by hand (§5.1).
- Everything runs on GitHub's machines, which are free for a public repository. Never on a machine of our own: anyone can open a pull request that changes the workflows, so the organization keeps its runner away from public repositories.
- Windows and Linux are built for pull requests and releases, not again on `main`.
- Each app has a `Licenses` folder with the texts that its parts ask for. The project file collects them from the packages, and the check of each installer counts them. A new package with native code or its own license needs a line there and in `THIRD_PARTY_NOTICES.md`.
- A release has `SHA256SUMS.txt` next to the installers.
- The Unity package gets a tag of its own, `upm/v1.2.3`, which holds only the package (`tag-package.sh`). Unity shows the version in `package.json`, so the script writes it there. Our packages commit it to `main` instead, but that would need a way around the checks that `main` requires.

### Recordings in the tests

The tests of parsers use what the real tools wrote, shortened and with paths replaced:

| Tool        | Version                      |
| ----------- | ---------------------------- |
| Unity CLI   | 1.0.1, with Unity 6000.7.0f1 |
| Godot       | 4.8                          |
| Codex       | 2.18.0                       |
| Antigravity | 1.6.2                        |
| cloudflared | 2026.12.2                    |
| OpenH264    | 2.7.0                        |
| GitHub API  | 2026-12-28                   |

### Updates

- The desktop app reads the releases on GitHub when it starts and once a day (`Updates/`). Canopy sees normal releases, Canopy Dev those that end in `-dev`. What somebody built has version 0.0.0 and never looks. "Check for updates" in the settings looks at once, and tells "nothing newer" from "GitHub did not answer".
- It downloads and installs only after a click, and closes in the normal way first, so engines are closed and questions are asked. The tabs come back by themselves.
- The file must have the SHA-256 that GitHub shows for it. On macOS the new app must also meet the designated requirement of the running one, which is the same id and the same Developer ID. So on a Mac, control over the repository alone is not enough to replace Canopy.
- **macOS:** everything that can fail happens before Canopy closes. The new app waits next to the old one, on the same disk, and takes its place in one step. The old one is removed at the next start. Tried with the published 0.4.0 and 0.4.1.
- **Windows:** the setup program runs with `/UPDATE` and opens Canopy again. It is not signed yet, so only the hash protects it.
- **Linux:** the button leads to the download page. A `.deb` needs the administrator, and the folder of an archive belongs to the user.
- Phones update through their stores.

### Publishing

Grove Games publishes one official Canopy, and the mobile app connects to the user's own computer. Nobody has to publish a version of their own, and there is no server that costs money or holds data. Whoever does publish one uses another name, logo and account.

| System  | Where                                                          | Signed                                                                                                             |
| ------- | -------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------ |
| macOS   | `.dmg` on GitHub                                               | Developer ID and notarized. The Mac App Store is no option: its sandbox does not let Canopy run agents and engines |
| Windows | Microsoft Store, and setup on GitHub                           | The Store signs its own. The one on GitHub stays unsigned at first, and Windows warns                              |
| Linux   | `.deb` and `.tar.gz` on GitHub                                 | Not needed. Checksums tell whether the download is intact                                                          |
| iOS     | Firebase for Canopy Dev, then TestFlight and the App Store     | By Apple                                                                                                           |
| Android | Firebase for Canopy Dev, then Google Play and an APK on GitHub | Our upload key, Google signs                                                                                       |

- The apps are `com.grovegames.canopy` on every system, and `com.grovegames.canopy.dev` for development versions, like the Unity package. An id cannot change once an app is in a store.
- macOS is the one where signing cannot wait. It refuses a downloaded app that is not notarized until the user allows it in System Settings.
- Guideline 4.2.7 wants a remote desktop app that mirrors specific software to stay on the local network. Canopy is a client for an agent with a view of the game, not a remote desktop, and the App Store has apps of that kind that connect from anywhere: Paseo and Remote Ctrl for coding agents, PS Remote Play and OneCast for games (their descriptions, read on 2026-12-28). So the connection from outside (N3c) stays on in the App Store too, and the notes for the reviewer describe it. Apple accepted the first version (0.11.1) this way on 2026-12-30. If a later reviewer sees it differently, those apps are the answer. The reviewer has no computer with Canopy, so the example (§8) is there for them; guideline 2.1 wants Apple to agree to a demo mode instead of an account before the review. Consent before messages go to the maker of an agent (5.1.2) is in §8. The app must not name other mobile systems (2.3.10), so it links to the repository and not to a page with an APK (all read on 2026-12-28).
