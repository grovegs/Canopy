# Spike 4: Unity's picture without macOS

**Result: passed on macOS (2026-12-30), and the Editor draws out of sight on Windows and Linux (2026-12-31).** The Unity package can send the shared picture format (NV12, `docs/design.md`) without a native plugin: a compute shader turns the Game view into NV12, `AsyncGPUReadback` brings it to memory, and a thread sends it over a socket.

Throwaway code. Do not reference it from `src/`.

## Measured

Apple M2 Pro, macOS 15.4.1, Unity 6000.7.0f1 with URP, Metal, the sample project, the Editor hidden and the screen of the Mac locked. One run of 6 seconds each.

| Size      | Pictures | Game frames/s | Sent/s | Main thread per frame | Picture is late by | Processor |
| --------- | -------- | ------------- | ------ | --------------------- | ------------------ | --------- |
| 1600×1200 | Off      | 59.3          |        |                       |                    | 65 %      |
| 1600×1200 | On       | 58.1          | 57.6   | 0.02 ms               | 31 ms              | 79 %      |
| 1178×2556 | Off      | 59.3          |        |                       |                    | 61 %      |
| 1178×2556 | On       | 58.0          | 57.5   | 0.02 ms               | 31 ms              | 82 %      |

- Main thread is the time to ask for a picture. What the GPU needs for it was not measured.
- Late is the time from asking for a picture to having it in memory, about two frames. The shared surface on macOS has no such step, so macOS stays with it.
- The processor is Unity's alone, where 100 % is one core. The receiver only counted the pictures.
- No allocation per frame.

## What went wrong first

1. **10 frames a second, also without pictures.** The screen was locked, and Unity then wakes itself only 10 times a second. `EditorApplication.SignalTick` on every update brings 60 back. `EditorApplication.QueuePlayerLoopUpdate` does not.
2. **The picture was upside down.** On Metal the first row of the captured texture is the top one. The code turns it only where `SystemInfo.graphicsUVStartsAtTop` is false, which was not tried.

## Windows and Linux

Unity 6000.7.0f1 on GitHub's `windows-latest` and `ubuntu-latest`. These machines have no graphics card, so the processor draws everything: **the speeds say nothing about a real computer**, only that it works.

| System  | Started with              | Drawn with                  | Size      | Game frames/s | Sent/s |
| ------- | ------------------------- | --------------------------- | --------- | ------------- | ------ |
| Linux   | `-batchmode`              | OpenGL (Mesa llvmpipe)      | 1280×720  | 24.5          | 24.2   |
| Windows | `-batchmode -force-d3d11` | Direct3D 11 (Basic Render)  | 1280×720  | 16.2          | 11.6   |
| Windows | `-batchmode -force-d3d11` | Direct3D 11 (Basic Render)  | 1178×2556 | 5.0           | 3.3    |
| Windows | `-batchmode -force-d3d12` | Direct3D 12 (Basic Render)  | 1280×720  | 6.4           | 5.9    |
| Windows | `-batchmode`              | Direct3D 12, Unity's choice | 1280×720  | 6.3           | 5.8    |

- `-batchmode` without `-nographics` is enough: play mode runs, `WaitForEndOfFrame` and `ScreenCapture` work, and no window opens.
- The pictures are the right way up, with the right colors and the UI of the game.
- Linux needs a display even so. Without `DISPLAY` the Editor ended after 3 seconds. The trial had Xvfb.
- Vulkan was asked for on Linux, but Unity fell back to OpenGL on that machine.
- Without `-batchmode` the Editor did not get to the game within 210 seconds, on Xvfb, on a hidden Windows desktop and on the visible one. Why was not looked into, because it is not needed.

Still open:

- The speed with a real graphics card, and Vulkan.
- Input in play mode, and what the Editor's dialogs do in batch mode.
- `CanopyLink` uses a Unix socket and `ProjectKey` calls `realpath` from libc.

## Run it

Copy `Unity/` into the `Assets` of a copy of `sandbox/UnityApplication`, put `-unsafe` into its `csc.rsp` and take `-nullable:enable` out, then:

```bash
./measure.sh /Applications/Unity/Hub/Editor/6000.7.0f1/Unity.app/Contents/MacOS/Unity <project> <output folder>
python3 toimage.py <output folder>/1600x1200.nv12 picture.ppm
```

On Windows and Linux `try.py` does it all, with `UNITY_EDITOR` and the license in the environment: `activate`, `import`, `run` and `return`. It prints only chosen lines of Unity's log, because the log of a public repository is public.
