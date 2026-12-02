# Changelog

## 1.0.0 — unreleased

First public release: the personal AutoHotkey script rebuilt as a Windows tray app.

### TV
- Detects when the TV shows the PC: Android / Google TV over ADB (with "Learn PC input" for any brand), Roku TV,
  LG webOS (experimental), HDMI-CEC through a Pulse-Eight adapter (experimental), ping only, or manual.
- Xbox / PS button can wake the TV and switch it to the PC (Wake-on-LAN, ADB, Roku, LG, CEC).
- While TV mode is on (optional): the TV as main display, desk screens off, HDR on — always put back afterwards,
  also after a crash.
- Pauses during remote desktop sessions, reconnects after sleep, and can be paused from the tray menu.

### Games, sound and console home
- Games and emulators from Steam, Epic, GOG, Ubisoft, Xbox and your own folders go to the TV, with their sound
  (per program; the desk keeps its own sound).
- Console homes: Playnite, Steam Big Picture, or any other full-screen launcher.
- "Let's play" loading screens while the console home starts and after a game, with your own texts.
- Full resolution on the TV for games that would see a scaled-down TV (off / ask / automatic).
- Per-program options: stays at the desk, game launcher (closed after its game), sound stays, no full resolution.
- Keeps the TV game reading the controller while you click at the desk.

### App
- Settings window, step-by-step first-run setup (skippable), actions per trigger, 10 themes, notification sizes,
  10 tray icons.
- Xbox and PlayStation controllers; the app's own windows can be used with the controller; screen-reader support.
- Export / import settings, bug-report file with personal details removed, opt-in update check, translations.
- Undo all changes / `--uninstall`; settings from older versions are upgraded automatically.
- Releases for x64 and ARM64 with checksums and build attestation.
