# Spike 2: game view (macOS)

**Result: passed (2026-12-26).** Unity's Game view shows up next to the terminal in one Avalonia window through shared IOSurfaces, and clicks go back to Unity. The Unity Editor stays hidden.

Throwaway code. Do not reference it from `src/`.

## Acceptance

Apple M2 Pro, macOS 15.4, Unity 6000.3.26f1 (built-in render pipeline), Avalonia 12.2.2, 1920×1080, two full runs.

| Criterion                | Result | Measured                                                                                                       |
| ------------------------ | ------ | -------------------------------------------------------------------------------------------------------------- |
| 60 FPS                   | Pass   | 60.0 FPS composited, longest gap 27–34 ms; 60.2 FPS while the terminal prints as fast as it can                |
| Tap to response < 100 ms | Pass   | Median 18–20 ms, worst 30 ms, from sending the press to compositing the changed frame (120 presses, none lost) |
| ≤ 2 ms per Unity frame   | Pass   | +0.07–0.08 ms on average (2.40 → 2.48 ms), alternating off and on in 10 pairs of blocks                        |
| Clicks land correctly    | Pass   | A real macOS mouse event on the uGUI button triggers it; one at the mirrored spot does not                     |

How to read the numbers:

- Tap to response leaves out the final display refresh, up to 17 ms more at 60 Hz. The worst case is still about 50 ms.
- The overhead test ran uncapped at about 400 FPS, so about half the frames found no free surface and skipped the copy. Even if the whole cost fell on the other half, it would be about 0.15 ms.
- The sample is simple: 600 cubes, one button. A real URP project has not been measured.

## What went wrong first

1. **Global IOSurface ids don't work** across processes on this macOS version. Surfaces now travel as Mach ports.
2. **The plugin crashed Unity** by encoding into Unity's own command buffer while an encoder was open. It now submits that buffer and copies in its own, on the same queue.
3. **Clicks missed uGUI.** During the input update, `Screen.width` describes whichever Editor window is current. The mapping now uses the captured frame's size.
4. **The picture was upside down.** The import needs `TopLeftOrigin = true`.
5. **Killing the Editor in Play mode** brings up "Recovering Scene Backups" at the next start. Canopy now asks Unity to leave Play mode and quit.

## Keeping Unity out of sight

`unity open --batchmode` opens no window, but renders no cameras either. The full Editor is started instead and hidden: `hide-launch.js` hides it until the plugin loads, then the plugin makes its windows transparent and removes the Dock icon. The splash is still visible for about 0.2 s.

**Unsolved:** the Editor's dialogs are hidden too, so an Editor waiting for an answer looks frozen.

## Not verified

- Clicking by hand, dragging, scrolling, keyboard input, and the old Input Manager.
- Resizing the game view while streaming, HDR, URP and HDRP.
- An Editor the user opened, Intel Macs, and Windows.
- Long sessions: each run lasted about a minute.

## Run

```bash
Native/build.sh       # plugin and host library
./bundle.sh           # GameViewSpike.app
./open-hidden.sh      # Unity, hidden, in Play mode
open -n bin/GameViewSpike.app --args --cwd DIR -- /path/to/claude
```

Closing the window also quits Unity. On a fresh checkout, first create the scene:

```bash
/Applications/Unity/Hub/Editor/6000.3.26f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath Unity -executeMethod SampleSetup.Create
```
