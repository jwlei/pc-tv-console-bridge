# PlayBridge

Turn the TV connected to your Windows PC into a game console, while the PC at your desk stays yours.
(Formerly "PC–TV Console Bridge"; settings from that name are moved over automatically.)

PlayBridge is a small tray app. It notices when your TV is actually showing the PC, and then:

- sends your games, emulators and your **console home** (Playnite, Steam Big Picture or another launcher) to the TV,
- plays their **sound on the TV** while your desk keeps its own sound,
- keeps the TV game **reading the controller** while someone works at the desk,
- shows a calm **"Let's play" screen** instead of the bare desktop while things load,
- and puts everything back when the TV switches to something else or turns off.

The Xbox button (or the PS button) works like on a console: it can turn the TV on, switch it to the PC and open your
console home.

<p>
  <img src="docs/images/tv-splash.png" width="480" alt="The loading screen on the TV: LET'S PLAY, a thin progress bar and 'Back to Playnite'">
  <img src="docs/images/tray-menu.png" width="240" alt="The tray menu with TV mode, mouse lock, keep TV game active, sound follows windows and pause">
</p>

> **Status:** version 1.0. It runs daily on the author's setup (Android TV, Playnite). Roku, LG webOS and HDMI-CEC
> support are new and marked *experimental* in the app: reports from owners of those TVs are very welcome.

## Contents

- [Requirements](#requirements)
- [Install](#install)
- [First start](#first-start)
- [Setting up ADB (Android / Google TV)](#setting-up-adb-android--google-tv)
- [How it decides that the TV shows the PC](#how-it-decides-that-the-tv-shows-the-pc)
- [Using it](#using-it)
- [Settings](#settings)
- [Command line](#command-line)
- [Works well with / can conflict with](#works-well-with--can-conflict-with)
- [Troubleshooting](#troubleshooting)
- [Uninstall](#uninstall)
- [Security and privacy](#security-and-privacy)
- [Translations](#translations)
- [Building from source](#building-from-source)

## Requirements

- **Windows 10 (version 2004 or later) or Windows 11**, 64-bit (x64 or ARM64). No .NET install needed.
- The TV connected over HDMI as an **extended** display (not mirrored), with its HDMI sound device enabled.
- For the TV to be noticed automatically, one of:
  - an **Android / Google TV** (TCL, Sony, Philips, Hisense, Xiaomi, Chromecast with Google TV…) with network
    debugging on, and Google's [platform-tools](https://developer.android.com/tools/releases/platform-tools)
    (`adb.exe`) — the most complete option, see [Setting up ADB](#setting-up-adb-android--google-tv);
  - a **Roku TV**;
  - an **LG webOS** TV (experimental);
  - any TV through a **Pulse-Eight USB-CEC adapter** and [libCEC](https://github.com/Pulse-Eight/libcec) (experimental);
  - any TV that answers on the network (**ping only**: on = showing the PC);
  - or **manual**: hotkey, tray menu and the Xbox / PS button.
- A controller for the console features: **Xbox and compatible (XInput)** controllers, or **PlayStation**
  (DualShock 4, DualSense) over USB or Bluetooth, or (experimental) the **Switch Pro Controller** over Bluetooth.
- Optional: [Playnite](https://playnite.link/), Steam, or another full-screen launcher as your console home.

## Install

1. Download `PlayBridge-<version>-win-x64.exe` (or `-win-arm64.exe`) from
   [Releases](https://github.com/jwlei/pc-tv-console-bridge/releases).
2. Optional but recommended: check the download (see [Security and privacy](#security-and-privacy)).
3. Put it in a folder of its own, for example `%LOCALAPPDATA%\Programs\PlayBridge\`, and start it.

Windows SmartScreen may warn about an "unrecognised app" until the release is code-signed: choose **More info → Run
anyway** after checking the download. The app runs with your normal rights; it never asks for administrator rights.

### Updating

Download the new version and start it: PlayBridge asks to switch, closes the running version and keeps your settings.
Then delete the old file. (Same file name and folder? Run `PlayBridge.exe --exit` first, then replace the file.)

## First start

A short setup opens. Every step can be skipped, or the whole setup postponed (tray menu → **Set up…** until it's done).

<img src="docs/images/setup-welcome.png" width="560" alt="The first-run setup, step 1 of 5, with a progress bar and Set up later / Start buttons">

1. **TV** — which screen is the TV (**Identify screens** shows a number on each), and how the app can tell the TV
   shows the PC. See the [TV setup guide](docs/tv-setup.md) for your TV brand.
2. **Sound** — the TV's sound output, and your desk's.
3. **Console home** — Playnite, Steam Big Picture, another launcher, or none.
4. **Done** — start with Windows (recommended).

## Setting up ADB (Android / Google TV)

ADB (Android Debug Bridge) is Google's tool for talking to Android devices over the network. PlayBridge uses it to ask
the TV which input it shows, and to wake the TV and switch it to the PC. It takes about five minutes, once.

**1. Turn on developer options on the TV**

1. On the TV: **Settings → System → About** (on some TVs **Settings → Device preferences → About**).
2. Select **Android TV OS build** (or **Build**) seven times. The TV says "You are now a developer".

**2. Allow ADB over the network**

1. Go back to **Settings → System → Developer options** (or **Device preferences → Developer options**).
2. Turn on **USB debugging**.
3. If there is a separate **Network debugging**, **ADB over network** or **Wireless debugging** switch, turn it on too.
   (Most TVs allow network ADB with USB debugging alone.)

**3. Give the TV a fixed address**

In your router, reserve the TV's IP address ("DHCP reservation" or "static lease"), or note its network name. The
TV's address is in **Settings → Network & Internet → (your network)**.

**4. Get ADB on the PC**

1. Download Google's [SDK Platform-Tools for Windows](https://developer.android.com/tools/releases/platform-tools).
2. Unzip it to a folder that stays, for example `C:\platform-tools\`. No install is needed.

**5. Connect PlayBridge**

1. Settings → **TV** → TV detection: choose **Android / Google TV (ADB)**.
2. Enter the TV's name or address.
3. Next to **ADB (adb.exe)**, press **Find**, or **Browse…** to the `adb.exe` you unzipped.
4. Press **Test now**. The TV asks **Allow USB debugging?**: tick **Always allow from this computer** and choose
   **Allow** (with the TV remote). Press **Test now** again: it should say the TV answers.
5. Press **Learn PC input…** and follow the two steps (TV on the PC, then on another input). Now only the PC's input
   counts.
6. Optional: **Wake the TV with the controller** → press **Find** while the TV is on, and turn on **Xbox / PS button
   wakes the TV**. In the TV's settings, turn on **network standby** / **Wake on LAN** so it can be woken.

**If it doesn't work**

- *"ADB couldn't ask it"*: the TV hasn't allowed this PC yet (step 5.4), or network debugging is off. Some TVs turn
  it off after an update: check step 2 again.
- *The "Allow" question never shows*: on the TV, Developer options → **Revoke USB debugging authorizations**, then
  press Test now again.
- *Works, then stops after the TV sleeps*: turn on network standby / quick start in the TV's settings.
- To take the permission back at any time: Developer options → **Revoke USB debugging authorizations**.

What ADB allows on the TV, and why that's safe here: see [Security and privacy](#security-and-privacy). Other TV
brands: [TV setup guide](docs/tv-setup.md).

## How it decides that the TV shows the PC

HDMI alone can't tell: TVs keep the connection alive when they are off or on another input. So the app asks the TV:

```
every 3 s: is the TV on? (ping)
  no answer twice  → TV is off
  answers          → which input is on screen? (ADB / Roku / LG)  — HDMI-CEC: on/standby
     the PC        → "TV switches to the PC"   (TV mode on, console home opens if a controller is on)
     something else→ "TV switches to another input" (after 10 s: TV mode off, everything back to the desk)
```

What happens on each of those (and on the Xbox / PS button) is yours to choose in **Settings → Behaviour**.

<img src="docs/images/settings-behaviour.png" width="560" alt="Settings, Behaviour page: per trigger the TV mode, console home and mouse lock choices">

## Using it

- **TV mode** is the "console" state: games and their sound go to the TV. It switches by itself, or by hand with the
  tray menu or the hotkey (**Ctrl+Alt+Shift+T** by default).
- **Xbox / PS button**: by default turns TV mode on and opens the console home (never over a running game). With
  **Wake the TV and switch it to the PC** on (Settings → Behaviour), it also turns the TV on and onto the PC. Only
  player 1's button counts (the first controller connected), unless Settings → Controller → **Every controller can
  use the Xbox button** is on. A short rumble tells you it worked.
- **Why did (or didn't) it do that?** The tray menu shows the last thing that happened and what the app did about it,
  e.g. "Xbox button, 1 min ago: a game is running, console home left alone".
- **Move a window** between the desk and the TV: **Ctrl+Alt+Shift+M**.
- **Mouse lock** (**Alt+Shift+Z**): the mouse can't wander onto the TV while you work.
- **Keep the TV game active**: Windows gives keyboard and controller to one window at a time; the app tells the game
  on the TV it's still active when you click at the desk, so the controller keeps working there.
- **Pause** (tray menu): stops everything for a while, e.g. while streaming. Remote desktop sessions pause it by
  themselves.
- The app's own windows can be used **with the controller**: D-pad or left stick to move, A / ✕ to select, B / ○ to
  close.

## Settings

Double-click the tray icon (or tray menu → **Settings…**, or start the program a second time). Changes are saved as
you go. The window can be resized and maximised. **Search** (Ctrl+F) finds any setting on any page, even with a typo,
and points at it.

| Page | What |
|---|---|
| **General** | Start with Windows, notifications, update check (off by default), language, hotkeys, the setup, undo all changes. |
| **Games** | Game folders (Steam, Epic, GOG, Ubisoft, Xbox found automatically, plus your own), **full resolution on the TV** (ask for each game / always / never) and per-program options: type (by folder, game, game launcher, desk program), sound stays put, keep its resolution, TV main screen (the TV is the main display while that game runs). |
| **TV** | Display options while TV mode is on (the TV as main display, desk screens off, HDR on), the TV screen, the desk screen, how the TV is detected, waking the TV with the controller. |
| **Sound** | Sound follows the windows, per program; the TV and desk outputs; the method (Windows' own per-app setting or NirSoft svcl). |
| **Console home** | Playnite, Steam Big Picture or another launcher. |
| **Actions** | What the TV switching, the TV turning off and the Xbox / PS button do. |
| **Controller** | Connected controllers, the PS / Home button, player 1 only or every controller, rumble, keep the TV game active. |
| **Appearance** | 10 colors, one color or one per action, notification size (up to 2× for the couch), position (8 spots) and screen, 10 tray icons, and the loading screens on the TV (texts you can change). |
| **Report a bug** | A bug-report file and a pre-filled GitHub form, the log, the self-test, export / import settings. |

<p>
  <img src="docs/images/settings-games.png" width="420" alt="Settings, Games page with per-program options">
  <img src="docs/images/settings-appearance.png" width="420" alt="Settings, Appearance page with colors, notification size and tray icons">
</p>

**Full resolution on the TV.** A TV usually runs at 200–300 % scaling. Games that aren't made for that see a smaller
TV (for example 1280×720 instead of 3840×2160). The app can give such a game Windows' own "high DPI scaling:
Application" setting, so it uses the full resolution from its next start. It applies at the desk too, so the default
is to ask once per game.

**Game launchers.** Some games open a launcher first and go back to it when you quit. Mark the launcher as a *game
launcher* (Settings → Games) and the app closes it after the game, so you land back in your console home.

## Command line

| Command | What |
|---|---|
| `--selftest` | Checks screens, TV detection, sound, controllers and more, read-only. Pipe it: `PlayBridge.exe --selftest \| more` |
| `--sound-test` | Tests per-app sound on the app's own process only. |
| `--bug-report <file.zip>` | Self-test, logs and settings with personal details removed, for an issue. |
| `--exit` | Closes the running copy cleanly (before an update). |
| `--uninstall [--keep-settings] [--keep-sound]` | Undoes every change the app made (see [Uninstall](#uninstall)). |
| `--preview` | Watches and logs what it would do, without moving or starting anything. |
| `--export-strings <file> [--language xx]` | Writes every text of the app, for translators. |

## Works well with / can conflict with

- **Playnite**: keep *Guide button switches to Fullscreen* off; this app handles the button and never opens Playnite
  over a running game. Playnite's Overlay add-on is recognised.
- **Steam**: *Guide button focuses Steam* (Steam → Settings → Controller) lets Steam take the Xbox button too. Steam
  Input and DS4Windows are fine with the PS button support (they share the controller).
- **DisplayFusion, PersistentWindows, FancyZones** and similar tools can move windows back after this app moved them.
  Turn off their rules for games, or for the TV screen.
- **HidHide** hides controllers from other programs, this one included.
- **Sunshine / Moonlight / Parsec**: use **Pause** while streaming.

## Troubleshooting

1. **Settings → TV → Test now** and **Settings → Report a bug → Run the self-test** say what works and what doesn't.
2. The log: tray menu → **Open log** (`%APPDATA%\PlayBridge\logs\bridge.log`). It records decisions and
   program names, never what you type or window titles.

| Problem | Try |
|---|---|
| The TV is never noticed as "showing the PC" | Android TV: network debugging on, the PC allowed on the TV (a question appears the first time), then **Learn PC input**. Roku: *Control by mobile apps* → *Network access* not *Disabled*. |
| A game's sound stays at the desk | Some programs only move their sound when they start a new stream: restart the game (the app tells you when this happens). |
| A game opens on the desk screen | Turn on **Make the TV the main display** (Settings → Behaviour), or use borderless/windowed mode in the game. |
| A game can't select the TV's resolution | Settings → Behaviour → **Full resolution on the TV**, then restart the game. |
| The Xbox button doesn't wake the TV | The TV must stay reachable in standby: *network standby*, *Wake on LAN* or *Quick Start+*; then **Find** on Settings → Behaviour. |
| "… runs as administrator" notification | Windows doesn't let a normal program move an administrator's windows. Start that game or launcher without "Run as administrator" (its shortcut → Properties → Advanced, and Compatibility). |
| A game always opens on the desk screen | Settings → Games → per-program options → **TV main screen** for that game, or Settings → Behaviour → the TV as main display for all of TV mode. |
| The controller stops working in the TV game when you click at the desk | Settings → Controller → **Keep the TV game active** (most games accept it; a few don't). |

Reporting a bug: Settings → **Report a bug** → **Save a bug report file…** and attach it to a
[new issue](https://github.com/jwlei/pc-tv-console-bridge/issues/new/choose).

## Uninstall

Settings → General → **Undo all changes and exit** (or `PlayBridge.exe --uninstall`) removes:

- the start-with-Windows entry,
- the full-resolution setting it gave games,
- every program's own sound output (like the Reset button in Windows' *App volume and device preferences*),
- adb's background service,
- optionally your settings and logs (`%APPDATA%\PlayBridge`).

Then delete the program file (and its folder, if you made one just for it). Not undone: Playnite's own Fullscreen screen and filter settings, and the TV's
permission for this PC (TV → Developer options → *Revoke USB debugging authorisations*).

## Security and privacy

- Runs with your normal user rights; no service, no driver, no administrator rights.
- No telemetry. Network traffic only to the TV address you set (ping, ADB / Roku / LG), Wake-on-LAN on your local
  network, and — only if you turn it on — a daily check of GitHub's latest release.
- **About ADB:** allowing this PC on an Android TV gives it the same control as a developer cable: it can read what's
  on screen and run commands on the TV. The app only asks which app and input are in front, wakes the TV and opens
  the PC's input. Allow only your own PC, keep the TV on your home network, and revoke the permission when you stop
  using the app (TV → Developer options).
- Releases are built by GitHub Actions from this repository, with SHA-256 checksums and a build attestation:

  ```powershell
  gh attestation verify PlayBridge-1.0.0-win-x64.exe --repo jwlei/pc-tv-console-bridge
  Get-FileHash PlayBridge-1.0.0-win-x64.exe   # compare with SHA256SUMS.txt
  ```

See [SECURITY.md](SECURITY.md) to report a problem.

## Translations

The app is in English. Translations are JSON files: run `PlayBridge.exe --export-strings de.json`, fill in
the empty values (keep `{0}`-style placeholders), and put the file in a `lang` folder next to the program or in
`%APPDATA%\PlayBridge\lang\`. Choose it in Settings → General → Language. Pull requests with translations are
welcome.

## Building from source

```powershell
dotnet build PcTvConsoleBridge.slnx -c Release
dotnet test  PcTvConsoleBridge.slnx -c Release
dotnet publish src/PcTvConsoleBridge.App -c Release -o publish             # -> publish\PlayBridge.exe (x64)
dotnet publish src/PcTvConsoleBridge.App -c Release -r win-arm64 -o publish-arm64
```

Needs the .NET 10 SDK. See [CONTRIBUTING.md](CONTRIBUTING.md) for how the code is organised.

[How PlayBridge is built and shipped](docs/how-it-is-built.md) explains the design, the checks on every change and the release process.

## License

[MIT](LICENSE). Bundled fonts: Space Grotesk and Inter, under the SIL Open Font License.
