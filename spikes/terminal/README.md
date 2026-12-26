# Spike 1: terminal

**Result: passed (2026-12-26).** `SvcSystems.UI.Terminal` 2.3.8 with `Porta.Pty` 2.2.6 runs Claude Code 2.1.358 in an Avalonia 12.2.2 window on macOS arm64. RoyalTerminal was not needed and not tried. All packages are MIT.

Throwaway code. Do not reference it from `src/`.

## Acceptance

| Criterion   | Result | Evidence                                                                                                                    |
| ----------- | ------ | --------------------------------------------------------------------------------------------------------------------------- |
| Colors      | Pass   | Truecolor pixels are exact; 256 colors, styles, box drawing and emoji checked by eye                                        |
| Shortcuts   | Pass   | 13 key encodings, including Shift+Enter and Esc under the Kitty protocol; Shift+Tab and Ctrl+O also tried in Claude Code    |
| Paste       | Pass   | 230 KB of multi-line Turkish and emoji through bracketed paste, byte for byte, in tens of milliseconds                      |
| Turkish     | Pass   | Typing, output split mid-character, Option symbols, and native macOS dead keys                                              |
| Resize      | Pass   | 40 rapid resizes: the program sees the final size and long lines reflow without loss                                        |
| Long output | Pass   | 100,000 lines in 2–3 s; UI latency during the flood p99 about 8 ms, worst 19–26 ms; the view holds still while reading back |
| Fidelity    | Pass   | One Claude Code session replayed in xterm.js 5.5: 0 of 415 lines differ                                                     |

## What the host must add

The control works, but not out of the box. Each of these was a real failure first:

1. **Input method client.** The control offers none, so Avalonia never consults the macOS input system and Option+U, U gives `¨u` instead of `ü`. See `TerminalInputClient`.
2. **Option composes text.** Set `OptionAsMetaKey = false`, and leave composing keys unhandled in `KeyDown`. See `ComposingTerminalControl`.
3. **Cmd shortcuts.** Copy, paste, select all and font size are the host's job. The control clears the selection on every key, even a bare Cmd.
4. **Scrollback trimming.** Once scrollback is full, text being read slides away. `TerminalPane.Feed` corrects it with `TrimmedLines`.
5. **Scroll bar column.** Reserve it, or the first scrollback line costs two columns and makes the program redraw.
6. **Palette.** The default ANSI blue is unreadable on a dark background.

Items 1, 2, 4 and 5 are worth reporting upstream.

## Not verified

- Hands-on use with a physical keyboard and mouse in the real window. Claude Code was driven through a headless Avalonia window; only the dead-key test used a real macOS window.
- A model reply. Claude Code ran with an empty config and no login, using its UI and `!` commands.
- A Turkish keyboard layout, press-and-hold accents, and IMEs with a candidate window (no preedit is shown).
- Codex (not installed), Windows, Linux, and Native AOT.

## Run

```bash
./bundle.sh
open -n bin/TerminalSpike.app                                  # login shell
open -n bin/TerminalSpike.app --args --cwd DIR -- /path/to/claude
dotnet run -c Release --project Checks -- /tmp/out             # headless checks, writes PNGs
open -n bin/TerminalSpike.app --args --selftest /tmp/ime.txt -- /bin/cat   # native keys, takes focus briefly
```
