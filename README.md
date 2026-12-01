# PC–TV Console Bridge

Turn your Windows PC into a TV console, while the PC at your desk stays yours.

PC–TV Console Bridge is a small tray app. It watches whether your TV is actually showing the PC's HDMI input. When
it is, it sends your games, emulators and your "console home" (Playnite first, Steam Big Picture and others next) to
the TV together with their sound. It keeps the TV game reading the controller while someone else keeps working at the
desk, and puts everything back when the TV switches away or turns off.

> **Status: in development (v0.1).** The behaviour below runs daily on the author's setup as a prototype script and
> is being rebuilt as a proper Windows app with a settings screen. There is no release to download yet. A full setup
> and usage guide comes with v1.0.

## What it will do

- **Know when the TV is showing the PC.** It pings the TV (on or off) and, on Android/Google TVs, asks it over
  ADB which input is on screen. HDMI alone can't tell: TVs keep the connection alive when off or on another input.
  TVs without ADB can use ping-only or manual mode.
- **TV mode on** when the TV switches to the PC; **off** a few seconds after it switches away or turns off. Hotkey,
  tray menu and the Xbox button work as manual overrides.
- **Games and emulators go to the TV**: anything from your game folders (Steam, Epic, GOG, emulators…), including
  windows that open later or move themselves back.
- **Sound follows the windows**, per app: the game plays on the TV while your desk keeps its own sound.
- **The TV game keeps reading the controller** while you click around at the desk.
- **Console home integration**: Playnite Fullscreen opens on the TV when you switch to the PC with a controller on
  (not when you just watch a movie), never over a running game, and goes back to the tray when the TV leaves.
  Steam Big Picture and custom launchers (LaunchBox Big Box, ES-DE…) through launcher profiles.
- **Remembers window positions** per screen, by monitor hardware ID.
- **"Let's Play" loading screen** on the TV while the console home starts, with a learned time estimate.
- **Settings screen and first-run setup**: no config files to edit.

## Requirements (planned for v1.0)

- Windows 10 22H2 or Windows 11, 64-bit. No .NET install needed (one self-contained `.exe`).
- The TV connected over HDMI as an **extended** display, with its HDMI sound device enabled.
- For automatic detection: an Android/Google TV with network (ADB) debugging turned on, a fixed IP address or a
  host name for it, and Android [platform-tools](https://developer.android.com/tools/releases/platform-tools)
  (`adb.exe`). Other TVs: ping-only or manual mode.
- An XInput controller (Xbox or compatible) for the Guide button features.
- Playnite (Fullscreen mode), Steam, or another launcher.

## Security and privacy

Runs with your normal user rights, opens no network port, sends no telemetry, and talks only to the TV address you
set. See [SECURITY.md](SECURITY.md).

## Building from source

```powershell
dotnet build PcTvConsoleBridge.slnx -c Release
dotnet test  PcTvConsoleBridge.slnx -c Release
dotnet publish src/PcTvConsoleBridge.App -c Release -o publish   # -> publish\PcTvConsoleBridge.exe
```

Needs the .NET 10 SDK.

## Repository layout

| Path | What |
|---|---|
| `src/PcTvConsoleBridge.Core` | Decision logic (no Windows APIs, unit-tested) |
| `src/PcTvConsoleBridge.App` | The WPF tray app |
| `tests/` | Unit tests |
| `design/loading-screen/` | Loading-screen designs; the chosen one sets the look of the whole app |
| `tools/diagnostics/` | Probes for finding out how your TV and PC behave |

## License

[MIT](LICENSE)
