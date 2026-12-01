# Tools

## diagnostics/

Probes used to find out how a TV and PC behave. They only read; they don't change anything.

| Script | What it shows |
|---|---|
| `tv-state.ps1 -Tv <ip> -Label <name> [-Adb <path>]` | What an Android/Google TV reports over ADB (app in front, input sessions, settings). Saves `tv-<name>.json` next to it. Take one snapshot with the TV showing the PC and one on its home screen, then compare them to find your TV's detection signal. |
| `scan-lan.ps1 -Prefix <a.b.c> -Label <name>` | Which devices answer on a home network. Run it with the TV off and again with it on to find the TV's address. Saves `lan-<name>.xml`; load it with `Import-Clixml`. |
| `ddc-test.ps1` | Asks each screen over DDC/CI for its input source and power state. Most TVs don't answer. |
| `input-probe.ahk` | Runs for 90 s and logs real key presses, key presses sent by programs, and controller buttons. **Its log records everything you type: delete it after use.** |
| `list-windows.ahk <exe>` | A program's visible windows: position, size, state and screen. |
| `window-style.ahk <exe>` | Per window: title bar, fullscreen, maximised and always-on-top. |

The `.ahk` probes need [AutoHotkey v2](https://www.autohotkey.com/).

Snapshots (`tv-*.json`, `lan-*.xml`) and logs contain device names and IP/MAC addresses. `.gitignore` keeps them
out of the repository.
