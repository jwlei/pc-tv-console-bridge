# Changelog

## 1.0.12 — 2026-12-29

### Fixed
- Calling the Playnite Overlay over a game no longer acts like a keyboard shortcut (Alt+Tab, a game's menu bar).
  PlayBridge pressed Alt for a moment to bring the overlay to the front; it now only releases Alt.
- Playnite's own windows (game splash screen, menus) no longer take the keyboard from a game that is starting or
  running. That minimised exclusive-fullscreen games and left others black.
- "TV as main display" now lasts for the whole TV mode. When a game or the TV changed the picture mode, Windows
  went back to its saved layout: games and Playnite's menus then opened at the desk and were dragged to the TV.
  PlayBridge notices it within a few seconds and makes the TV the main display again (at most 3 times in 2 minutes).
- A game that keeps moving its window off the TV is left alone after 3 moves in 30 seconds (with a notification),
  instead of being moved back every few seconds, which made the screens flicker and could leave the game black.
- A minimised game on the TV is no longer told it is active when you click at the desk.
- One failed step while acting on a TV check (a locked file, say) no longer stops the app from noticing the TV until
  it is restarted.
- The display layout or HDR that Windows refused to put back (the PC was locked, a remote session) is tried again when
  you unlock the PC and every few minutes, instead of waiting for the next TV mode. HDR could stay on for good.
- "Disconnect the TV while TV mode is off" also works when Windows brings the TV back as the main display: your desk
  screen takes over in the same step. Before, the TV stayed the main display for up to an hour.
- "TV as main display", "desk screens off" and HDR are applied when Windows only sees the TV after TV mode turned on.
- TV mode no longer gets stuck waiting for the screens after it started Steam first and there was nothing to change.
- The tray menu names the detection method in use when the TV can't be asked, and manual mode no longer shows an ADB
  error.
- The TV coming back while Playnite was still closing: Playnite now opens on the TV once it has closed. Before, the
  two got in each other's way and the TV could end up without Playnite. The same goes for the TV leaving while it opens.
- Playnite is no longer restarted while the screens are still being rearranged at the start of TV mode, or because one
  of its two windows is at the desk while the other is on the TV.
- Big Picture and custom launchers that keep leaving the TV are left alone after 3 moves in 30 seconds.
- PlayBridge using the processor all day at the desk when a program that had played on the TV wasn't running.
- Android TV 12 and older: the app in front wasn't recognised, so TV mode never turned on, and "Learn PC input" could
  still say "Found it".
- Settings → Games → Per-program options: choosing "Game" did nothing. It now makes a program outside the game folders
  a game. "By folder" is the new name for "nothing chosen".
- Borderless full-screen programs at the desk are no longer shrunk to leave room for the taskbar.
- Settings and setup: after a switch or choice, the keyboard, controller and screen reader stay on that control
  instead of starting again at the top.
- Opening Settings during the setup, or changing something in the tray menu: the setup no longer overwrites it at the
  end. While the setup is open, Settings brings it to the front.
- Importing a settings file shows the programs it would start and asks first. Programs in network folders
  (`\\server\...`) are no longer started; a mapped drive letter still works.
- Starting a downloaded update while the old version runs: it asks to switch. Before, the old version just opened its
  Settings and kept running.
- "Undo all changes" said to delete the program's folder, which could be your Downloads folder. It now names the file.
- Playnite that opens half across two screens, or in the wrong size, is put back to fill the TV.
- Sound: a browser opening a tab no longer counts as "started again" (a check and a log line every minute), and
  sound isn't moved while the screens are still being rearranged at the start of TV mode.

## 1.0.11 — 2026-12-08

### Changed
- The control the controller or keyboard is on now has a bright frame (the questions on the TV, the tray menu,
  Settings, the setup). Before it only had a faint tint, which looked the same as the mouse hovering and was hard
  to see from the couch.
- The TV loading screen's status, time left and messages are about twice as large, and the "B closes this screen"
  hint is a solid colour instead of see-through, so they can be read from across the room.
- Settings, the setup and the tray menu: no text smaller than 12 px (hints and group headings were 10–11 px).
- Screen readers read headings as words ("Behaviour") instead of letter by letter.

## 1.0.10 — 2026-12-08

### Fixed
- With "TV as main display" on, a Steam game started from the console home also started Steam while the TV was the
  main display, and Steam kept the TV's scaling at the desk afterwards: three times too big, too large to snap into
  a window zone, until it was restarted. Steam is now started in the tray before the TV becomes the main display.
  If Steam still started at the TV's scaling (for example after updating itself), PlayBridge offers to restart it
  when TV mode turns off.

## 1.0.9 — 2026-12-06

### Fixed
- Waking the TV with the Xbox button could leave it on its last input. A TV that is still starting up can ignore the
  switch to the PC, so the switch is now sent again (up to three tries) until the TV shows the PC. With "Disconnect
  the TV from Windows" on, the TV is connected first, so the PC input has a picture when the TV gets there.

## 1.0.8 — 2026-12-06

### Fixed
- When Windows refuses to put the display layout back (for example while it shuts down), PlayBridge now tries again
  at its next start instead of forgetting it changed the screens.

## 1.0.7 — 2026-12-05

### Fixed
- "Disconnect the TV from Windows" did nothing while the Settings window was open, so it looked broken right after
  switching it on. Now only Settings' TV and Sound pages (which list the TV's screen and sound output) and the setup
  keep the TV connected.
- With the TV disconnected (or any screen turned off by the app), a desk screen could be taken for the TV: Windows
  still lists the old monitor under the output that now drives the desk screen. Screens are now named after the
  monitor each output actually drives.

## 1.0.6 — 2026-12-05

### Fixed
- Saving a setting, waking the PC from sleep or ending a remote desktop session no longer forgets that TV mode is on:
  TV mode now still turns off when the TV leaves the PC, and the console home doesn't open again by itself.
- The console home is no longer restarted or moved while a game runs (that could stop the game's playtime count or
  cover the game). It happens once the game ends.
- When the TV leaves the PC during a game, the console home stays open for the game, then goes to the tray when the
  game ends. Before, it came to the front at the desk and took the focus.
- Display options (TV as main display, desk screens off, HDR) changed while TV mode is on now apply at once, not at
  the next TV mode.
- On exit, adb's background service keeps running while another program (scrcpy, Android Studio) has a device
  connected. Only PlayBridge's own TV connection is ended.
- Sound: the app's own program has its new name in "Sound never moves for".

### Added
- Settings → Behaviour → "Disconnect the TV from Windows" (off by default): while TV mode is off, the TV leaves
  Windows' screen layout, so windows dragged towards it no longer jump to its scaling and the mouse can't get lost on
  it. It comes back when the TV shows the PC, while Settings is open, when PlayBridge pauses or exits, and after a
  crash. Needs automatic TV detection.

### Changed
- Browsers: the tab is reloaded (F5) only when its sound really stayed on the old output, and only when the browser
  is in front. This now covers every common browser (Chrome, Edge, Brave, Opera, Vivaldi, Firefox and others). It can
  be switched off in Settings → Sound; you then get a notification instead.
- Questions (full resolution for a game, a game's launcher) wait until the game has ended. In TV mode they show on
  the TV, to answer with the controller (B = ask again later).
- Playnite restarting to move onto the TV now happens behind the loading screen.
- With "the TV is the main display", Playnite is told to use the main display, so Windows reordering the screens no
  longer puts it on the wrong one.
- New: when a game window opens right after another program of the same game, PlayBridge asks whether that program
  is the game's launcher.
- Settings → Behaviour explains what "the TV is the main display" also does (taskbar, new windows, desktop icons).
- The tray icon's tooltip is translated.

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
