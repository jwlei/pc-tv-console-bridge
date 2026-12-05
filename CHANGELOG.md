# Changelog

## 1.0.5 — 2026-12-05

### Fixed
- Notifications could stop appearing after you pressed B / ○ in the console home: the button closed the notification
  window when Windows had given it focus. Notifications and the TV loading screen can no longer be closed that way.

## 1.0.4 — 2026-12-05

### Fixed
- Waking the TV with the controller showed a black screen instead of the loading screen, and the console home opened
  on a desk screen first. With "the TV is the main display" on, the app now waits until Windows has finished moving
  the screens before it starts the console home and shows the loading screen.
- A game with its own launcher (set as "Game launcher") no longer shows "Back to …" when the launcher closes to
  start the game.

## 1.0.3 — 2026-12-05

### Fixed
- Programs closed while they were on the TV no longer reopen far too big at the desk, spread over several screens.
  They remember their size in pixels, and the TV is scaled much higher (this happened most with "the TV is the main
  display" on). A new program window bigger than its screen is now fitted into it.

## 1.0.2 — 2026-12-04

### Changed
- Settings → Behaviour: "Reset all actions to the defaults" is now at the bottom of the page, after all the cards.

## 1.0.1 — 2026-12-04

### Fixed
- Switching the TV to another input during a game and back again no longer opens the console home over the game.
  The game was moved to the desk while the TV was away, so it no longer counted as "on the TV".
- Switching the TV back within 2 s no longer sends the TV's windows to the desk after TV mode is already on again.
- The v1.0.0 downloads were built just before the last 1.0.0 changes (loading screen ETA, player-1 controller,
  smoother checks); this release includes them.

### Changed
- Settings → Actions is now **Behaviour**, right below General. It also holds "While TV mode is on" (from the TV
  page), "Wake the TV with the controller" (from the TV page) and "Full resolution on the TV" (from the Games page).

## 1.0.0 — 2026-12-03

First public release: the personal AutoHotkey script rebuilt as a Windows tray app.

### TV
- Detects when the TV shows the PC: Android / Google TV over ADB (with "Learn PC input" for any brand), Roku TV,
  LG webOS (experimental), HDMI-CEC through a Pulse-Eight adapter (experimental), ping only, or manual.
- Xbox / PS button can wake the TV and switch it to the PC (Wake-on-LAN, ADB, Roku, LG, CEC). On Android TVs whose
  own live-TV app is missing or disabled, the HDMI input key is used instead.
- While TV mode is on (optional): the TV as main display, desk screens off, HDR on — always put back afterwards,
  also after a crash.
- Pauses during remote desktop sessions, reconnects after sleep, and can be paused from the tray menu.
- Checks the TV every 3 s, and every second for a short while after the Xbox button, a change on the TV or waking
  it, so TV mode follows the TV quickly.

### Games, sound and console home
- Games and emulators from Steam, Epic, GOG, Ubisoft, Xbox and your own folders go to the TV, with their sound
  (per program; the desk keeps its own sound).
- Console homes: Playnite, Steam Big Picture, or any other full-screen launcher.
- "LET'S PLAY" loading screens while the console home starts and after a game, with your own texts: a slow light
  sweep, a bar that eases towards the time it usually takes (learned from the last starts) and the time left; they
  wait for the console home's first picture and fade out.
- Full resolution on the TV for games that would see a scaled-down TV (off / ask / automatic).
- Per-program options: type (game, game launcher closed after its game, desk program), sound stays put, keep its
  resolution, TV main screen (the TV is Windows' main display while that game runs).
- Programs running as administrator (whose windows Windows doesn't let a normal program move) are named once, with
  what to do.
- Keeps the TV game reading the controller while you click at the desk.

### App
- Settings window (resizable, opens on a double-click of the tray icon), step-by-step first-run setup
  (skippable), actions per trigger, 10 themes, notification size, position (8 spots) and screen, 10 tray icons
  (also on the taskbar button).
- Report a bug page: bug-report file and a pre-filled GitHub form.
- Search over every setting (Ctrl+F), forgiving typos; clicking a notification dismisses it.
- Xbox and PlayStation controllers, and the Switch Pro Controller (experimental). Only player 1's Xbox / PS / Home
  button counts unless every controller is allowed; a short rumble confirms it. The app's own windows can be used
  with the controller; screen-reader support.
- Tray menu shows how fresh the TV status is and the last decision with its reason ("Xbox button, 1 min ago: a game
  is running, console home left alone").
- Light on the PC: checks read the windows off the UI thread, run only when needed and slow down outside TV mode;
  the exe is compiled ahead of time for a faster start.
- Export / import settings, bug-report file with personal details removed, opt-in update check, translations.
- Undo all changes / `--uninstall`; settings from older versions are upgraded automatically.
- Releases for x64 and ARM64 with checksums and build attestation.
