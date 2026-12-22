# PlayBridge — development context

A Windows tray app that makes a TV on the PC's HDMI output behave like a game console while the desk PC stays
usable. It detects when the TV is actually showing the PC, sends games/emulators/the "console home" (Playnite first,
then Steam Big Picture and others) and their sound to the TV, keeps the TV game reading the controller while someone
works at the desk, and puts everything back when the TV leaves the PC input.

**Public repo**: https://github.com/jwlei/pc-tv-console-bridge (MIT). Being rewritten from a personal AutoHotkey
script into a C#/.NET 10 WPF tray app, in phases (below). The owner's machine details are in `docs/my-setup.md`
(git-ignored). **Never put the owner's IPs, host names, hardware IDs, device names, paths or Playnite IDs in
committed files** — they belong in the user's `settings.json` only.

**Name**: the app is **PlayBridge** (exe `PlayBridge.exe`, data `%APPDATA%\PlayBridge`, Run value `PlayBridge`,
mutex/events `Local\PlayBridge-…`), renamed from "PC–TV Console Bridge" on 2026-12-02. Code namespaces, projects
and the repo keep `PcTvConsoleBridge` / `pc-tv-console-bridge`. `AppIdentity.DataFolder` moves the old
`%APPDATA%\PcTvConsoleBridge` folder over once; `StartupRegistration` removes the old Run value.

## Files

| Path | What |
|---|---|
| `PcTvConsoleBridge.slnx` | Solution. `Directory.Build.props` (shared settings, warnings = errors), `Directory.Packages.props` (all NuGet versions), `global.json` (SDK 10.0.1xx+). |
| `src/PcTvConsoleBridge.Core/` | Decision logic only, no Windows APIs → fully unit-tested. |
| `src/PcTvConsoleBridge.Platform/` | Thin Windows layer: screens by hardware ID, window snapshots/moves/events, XInput Guide, per-app sound (native + svcl), `SafeProcess`, game-folder finder. |
| `src/PcTvConsoleBridge.App/` | WPF tray app (`PlayBridge.exe`): UI, theme (`Theme/Colors.xaml`), `--selftest`, `--sound-test`, `--icon-sheet <png>`, `--render-ui <folder>` (renders windows to PNG offscreen — use it to *see* UI changes). |
| `tests/PcTvConsoleBridge.Core.Tests/` | xUnit tests for Core. |
| `src/tv-mode.ahk` + `.ini` | **Private, git-ignored.** The legacy AutoHotkey script that still runs the owner's TV daily (started at logon by `Startup\TV Mode.lnk` → this path). Reference implementation for the port; retired at phase 4. |
| `design/loading-screen/` | Loading-screen designs. Chosen: `LightSweepEta.dc.html` — also the source of the whole UI style. |
| `tools/diagnostics/` | Probes used to discover how the TV/PC behave (generic, parameters for addresses). |
| `tools/playnite/` | **Private, git-ignored.** Owner's Playnite library maintenance scripts. |
| `.github/` | CI (build, test, publish exe), CodeQL, Dependabot. Actions pinned to commit SHAs. |

## How to work on it

- Build: `dotnet build PcTvConsoleBridge.slnx -c Release` (warnings fail the build).
- Test only what changed: `dotnet test tests/PcTvConsoleBridge.Core.Tests --filter "FullyQualifiedName~<Class>"`.
- Publish the single exe: `dotnet publish src/PcTvConsoleBridge.App -c Release -o publish`.
- Self-test (read-only, safe next to a running copy): `& <exe> --selftest | Out-String` (pipe it: it's a windowed exe).
  `--sound-test` checks per-app routing on the app's own process only (set → read back → clear).
  Exe: `src/PcTvConsoleBridge.App/bin/Release/net10.0-windows10.0.19041.0/win-x64/PlayBridge.exe`.
- Settings: `%APPDATA%\PlayBridge\settings.json` (the owner's was hand-made from the AHK values on 2026-12-02),
  `state.json`, `logs\bridge.log`.
- The owner tests on the real TV; ask them to do the physical step (switch input, press Xbox button) and read the log.
- Owner preferences: finish with a short "What I found / What I did / What to learn" summary; never leave background
  processes or headless browsers running; foreground test commands that exit on their own; commits as
  `jwlei <54099045+jwlei@users.noreply.github.com>`; run only the tests covering the change.
- Before every push: check the diff for personal data (IPs, host names, hardware/device IDs, user paths).

Legacy script (until phase 4): validate `& 'C:\Program Files\AutoHotkey\v2\AutoHotkey64.exe' /ErrorStdOut /validate
src\tv-mode.ahk`; self-test `... src\tv-mode.ahk --selftest` (last line "Nonexistent menu item" is expected).

## Rewrite plan (decided 2026-12-01)

Phases, each ends with a test on the owner's TV:
0. Repo, solution, CI, license, secrets check, public repo. **(done)**
1. Core logic + unit tests: TV state machine, window routing, placement store. **(done)** `Core/Tv`, `Games`, `Windows`,
   `Sound`, `Placement`: pure rules over snapshots (`WindowInfo`, `ScreenLayout`); the platform layer reads Windows and applies `MovePlan`s.
2. Windows layer: monitors by hardware ID, window move/activate, `SetWinEventHook`, XInput Guide (ordinal 100),
   per-app audio (IAudioPolicyConfig, svcl fallback), self-test command. **(done)** Settings/state model + atomic JSON
   store + rolling log came forward from phase 5. Window moving/events are built but first exercised in phase 3/4.
3. Detectors (`ITvDetector`: AndroidTvAdb / PingOnly / Manual) + tray menu. **(done, awaiting the owner's TV test)**
   `BridgeController` (App) runs the TV check (3 s) and Guide loop (100 ms) off the UI thread, decisions on the UI
   thread. **Preview mode**: window/sound/console-home actions only log `[preview] would …` while the AHK script still
   does them — compare `%APPDATA%\PlayBridge\logs\bridge.log` with `%TEMP%\tv-mode.log`. Tray menu, toasts:
   WPF windows in the splash style (`Ui/`); tray icon drawn at runtime (TV outline, filled = TV mode on).
4. `PlayniteProfile` (`ILauncherProfile`) with full parity → retire the AHK script. **(built 2026-12-02)**
   `IConsoleHome` (Core/Launchers) + `PlayniteRules`/`PlayniteConfig` (pure, tested) + `PlayniteHome` (Platform).
   `BridgeController` is split: `.cs` (detection, TV mode, toggles, state), `.Windows.cs` (moves, new windows,
   keep-active, console home, loading screen), `.Sound.cs`. `--preview` = log-only. `--import-legacy <tv-mode.ini>`
   merged the AHK's spots/routes into state.json.
   **Live copy**: `%LOCALAPPDATA%\Programs\PlayBridge\PlayBridge.exe` (published; registers itself
   in HKCU Run). Update it: `& "$env:LOCALAPPDATA\Programs\PlayBridge\PlayBridge.exe" --exit` (closes
   the running copy cleanly and waits) → `dotnet publish src/PcTvConsoleBridge.App -c Release -o
   "$env:LOCALAPPDATA\Programs\PlayBridge"` → start it. Dev builds in bin\ never register for start-up.
   The AHK script was deleted on 2026-12-02 (backup: Documents\pc-tv-console-bridge-legacy-script-backup.zip);
   `Startup\Playnite Guide.ahk.lnk.disabled` = the owner's old Guide-button script, disabled (it conflicted).
5. Settings window, first-run wizard, import of the owner's current values. **(built 2026-12-02)**
   Pages (`Ui/Pages/`): TV (screens + Identify, detection, adb Find/Browse, "Learn PC input" wizard, Test now), Sound,
   Games, Console home, Actions, Controller, Appearance, General (hotkeys, diagnostics, self-test, run setup). All
   pages edit one `SettingsDraft`; the window saves valid drafts 0.6 s after the last edit via
   `BridgeController.ApplySettings` (restarts only what changed); problems show above the page, nothing invalid is
   saved. Tray toggles go through the open draft (`App.ChangeSettings`). First-run `SetupWindow` (Welcome, TV, Sound,
   Console home, Done) with guesses (`WithGuesses`), saved at Finish. `TvInputLearning` (Core, tested) compares two
   ADB snapshots (on the PC / another input) → input setting, PC value, viewer activity — universal, not TCL-specific.
   Fonts bundled (Space Grotesk Medium/Bold, Inter Regular/Medium/SemiBold, OFL). Second start → opens Settings (another version → asks to switch, `SecondStart`);
   `--exit` → clean shutdown (named events). Window moves via `EVENT_OBJECT_LOCATIONCHANGE` (debounced 300 ms);
   polling reduced to 2 s (games) / 1 s (console home windows) as a safety net.
6. Steam Big Picture + custom launchers (LaunchBox Big Box, ES-DE, Pegasus …). **(built 2026-12-02)**
   `SteamBigPictureRules`/`CustomHomeRules`/`HomeWindowRules`/`ArgumentLine` (Core/Launchers/OtherHomes.cs, tested);
   `SteamBigPictureHome`/`CustomHome` (Platform). Steam: windows are steamwebhelper.exe class `SDL_app`, desktop client
   titled "Steam", Big Picture's title contains "Big Picture"; opened/closed with `steam.exe steam://open/bigpicture`
   / `steam://close/bigpicture` (Steam stays in the tray); steam.exe from HKCU\Software\Valve\Steam `SteamExe`
   (forward slashes). Homes without `MovesByRestart` are *moved* to the TV by `WatchHome`. Custom: program +
   arguments (split like a command line, never a shell) + optional title part; optionally closed when the TV leaves.
   Not yet tried on the owner's TV (they use Playnite).
   Loading screens (switches, title + line below for "starting" and "back from a game", live preview) live on the
   Console home page; texts in `LauncherSettings.StartTitle/StartText/ReturnTitle/ReturnText`, empty = defaults,
   `{home}` = the home's name (`LoadingScreenText`, `ConsoleHomeNames`, Core, tested).
   **Game launchers** (`Games.LauncherExes`, `Core/Games/GameLaunchers`, tested): games that open their own launcher
   and go back to it on quit (owner's example: a kart game's launcher). Counted as games anywhere; a launcher process's
   first main window = its launcher window; when another game window on the TV closes, launcher windows still open
   or shown again within 15 s get WM_CLOSE (once), so Playnite returns. Edited in Settings → Games → "Per-program
   options" (`ProgramOptions`, Core, tested: one row per program with Stays at the desk = `Games.IgnoredExes`, Game
   launcher = `LauncherExes`, Sound stays = `Sound.IgnoredExes` (Windows' own defaults hidden), No full resolution =
   `Games.NoFullResolutionExes`; the lists stay the source of truth).
   **Setup** (`Ui/SetupWindow`): progress bar of thin segments; "Set up later" on every step (also Esc/close) →
   `state.json` `setupPostponed` (no auto-open; tray menu shows "Set up…" while it's a first run, toast says so);
   "Skip this step" restores that step's part (TV+Desk / Sound / Launcher) from the settings before the setup; Done
   lists skipped steps. Finish → `BridgeController.SetupFinished()`. `--render-ui` adds setup-step/setup-done.
7. Loading screen ("LET'S PLAY", learned ETA) in WPF. **(done 2026-12-03, see "Smoothness, loading screen…")**
8. Detailed README, release workflow (checksums + build attestation), v1.0.0. **(built 2026-12-02, not tagged yet)**
   README (users), `docs/tv-setup.md` (per TV brand), `docs/RELEASING.md` (tag → `.github/workflows/release.yml`:
   x64 + ARM64 exe, SHA256SUMS.txt, build attestation; SignPath signing slot), CHANGELOG, CONTRIBUTING, issue forms
   (bug / feature / TV report), PR template, `lang/` (translations embedded in the exe). `docs/images/` come from
   `--render-ui` and must never show real hardware (TV and Sound pages list the real screens/outputs: excluded).
   Version 1.0.0 in Directory.Build.props; the owner decides when to push the tag (it publishes a release).

UI style (owner's requirement): settings, wizard, tray menu and notifications look like the loading splash — bg
`#0A0A0F`, text `#F2F2F7`, muted `#9A9AAE`, sweep greys `#A3A3B8`/`#D9D9E6`, tracks `#F2F2F7` @ 8 %, Space Grotesk 600
upper-case wide-spaced headings, Inter body (fonts bundled, never downloaded), thin 3 px glowing bars, borderless dark
frame with own title bar. Focus (2026-12-08 UI review): `FocusRing` (Controls.xaml) = 2 px `TextBrush` border drawn over
each control on `IsKeyboardFocused` (not a FocusVisualStyle: WPF shows those only after keyboard input, the controller
moves focus in code); hover only tints. Text floor 12 px at the desk; the TV loading screen uses 24–30 px on its
1920×1080 canvas, hint in solid `HintTextBrush`. Spaced headings via `TextBlock.ShowSpaced(s)` (sets the automation
name to the plain words). Notifications: custom toasts bottom-right of the desk main screen; on the TV only for TV
session events. WPF everywhere (no WebView2).
**Appearance** (added 2026-12-02, owner's request): `AppearanceSettings` — color mode `OneColor` (one accent) or
`PerAction` (on / off / info colors; problems always Amber); 10 muted palette colors (`ThemePalette`, tests enforce
≥4.5:1 contrast on #0A0A0F and ≤60 % saturation); 10 tray icon designs (`TrayIcons`, drawn by `Ui/TrayIconArt`).
Accent frames/glows toasts, menu frame and switches (`AccentFrameBrush`, `OnBrush` dynamic resources). Notification size (`AppearanceSettings.NotificationSize`: Normal 1× / Large 1.5× / ExtraLarge 2×, `NotificationSizes`): `ToastWindow` scales the whole card with a LayoutTransform (capped at 90 % of the screen width). Edited on the
Appearance page, saved immediately, live preview.
**Actions** (added 2026-12-02, owner's request, must stay universal): `ActionSettings` (Core/Settings/Actions.cs) —
per `ActionTrigger` (TV switches to the PC, TV switches to another input, TV turns off, Xbox button, Xbox button held
1 s) the user picks TV mode / console home / mouse lock actions + conditions. `TriggerInfo.All` describes triggers
and which `TvDetection` can notice them; `TriggerChoices` lists valid choices per trigger; `ActionPlanner.Plan` (pure,
tested) decides; `BridgeController.RunTrigger` executes. Defaults = the original script. The trigger cards (`Ui/ActionsPage`, top of
Settings → Behaviour) are built from those lists (new triggers/choices appear by themselves), uses the console home's own name, hides home rows when
none is set up and greys out triggers the detection method can't notice. Replaced `Launcher.OpenOnSwitchToPc`,
`Launcher.RequireController`, `Controller.GuideButtonOpensHome`.
**Settings window** (`Ui/SettingsWindow`, reworked 2026-12-02 on the owner's request): resizable (WindowChrome,
min/max/close, `MaximizedWindow` keeps a maximised borderless window off the taskbar), fixed 1100×800 on every page,
taskbar icon = the chosen tray design (`TrayIcon.WindowIcon`). Tray: click = menu, double-click = Settings. Page order:
General (default: start with Windows, notifications, updates, language, hotkeys, setup, undo), **Behaviour**
(renamed from Actions 2026-12-04, `Ui/Pages/BehaviourPage` over the draft: trigger cards, then While TV mode is on,
Wake the TV with the controller, Full resolution on the TV; validator prefix `Behaviour:` for those settings), Games
(folders, per-program options with one Type dropdown: By folder (nothing chosen) / Game (`Games.GameExes`) / Game launcher / Desk program + check boxes), TV (screens,
detection), Sound, Console home, Controller, Appearance (theme, notification size / position grid /
screen, tray icon, then `LoadingScreensPage`), and **Report a bug** at the bottom (`AtBottom`): bug-report file, GitHub
form pre-filled with the version (`ReportBugPage.IssueFormUrl`), log, self-test, export/import. UiKit: `Switch` (pill
with knob + On/Off word), `Dropdown` (styled ComboBox, `Dropdown`/`DropdownItem` styles) for screens, outputs, inputs,
detection, language; `Check` for table check boxes; `Group` (small upper-case label inside long cards: TV
detection, game folders, custom launcher); scroll bars styled app-wide. Contrast: hints `#B4B4C6`, card/field edges
`CardBorderBrush` (14 % white) with `CardFillBrush`. **Search** (`SettingsWindow.Search.cs`, Ctrl+F): builds every
page offscreen once and indexes the texts shown (with their card/heading as section; ToastCard previews skipped),
scores with `Core/Search/FuzzySearch` (phrase > word start > typo ≤1–2 edits > letters in order, tested), lists hits
in place of the page, Enter/click opens the page and highlights the text. Toasts: a click dismisses them (not
click-through, still never activate); they re-place themselves on WM_DISPLAYCHANGE/WM_DPICHANGED. Text style: short,
plain, says what happens.

Security rules: asInvoker (never admin), no listening sockets, no telemetry, network only ping + ADB to the configured
TV; start processes with `ProcessStartInfo.ArgumentList`, never a shell; validate hosts/paths; atomic file writes;
every external call has a timeout; logs never contain typed input.

## Release-readiness work (owner's picks, 2026-12-02)

Settings files are upgraded on load (`SettingsMigrations`, `SettingsStore.Open`; `version` = `SettingsMigrations.Current`,
old file kept as `settings.json.before-upgrade`): add a step for every renamed/reshaped setting, with a test. Logs
never contain window titles (program names only). `Tv.StopAdbOnExit` (default on) runs `adb kill-server` on exit.
Default hotkeys avoid Oem102 (missing on US keyboards). **Undo** (`UndoChanges`, Settings → General → "Undo all changes and exit",
`--uninstall [--keep-settings] [--keep-sound]`): Run entry, full-resolution flags (state list), every app's sound
output via `NativeAppAudioRouter.ClearAllRoutes` (IAudioPolicyConfig slot 27 = Windows' Reset button), adb
kill-server, optionally the data folder. Never run it on the owner's PC to test (it resets their routes/flags). **Pause** (`BridgeController.Session.cs`): remote desktop
sessions (SM_REMOTESESSION + SessionSwitch) pause everything automatically; tray menu → Pause by hand (streaming);
guards in `Every()`, `OnObservation`, the Guide loop and the window event handlers. Resume from sleep → detector
recreated (ADB reconnects). **Display options in TV mode** (`Tv.TvMainDisplay`, `Tv.DeskScreensOff`, `Tv.HdrInTvMode`, all default
off; `Platform/Screens/DisplayTopology` = QueryDisplayConfig/SetDisplayConfig without SDC_SAVE_TO_DATABASE, so
`RestoreSaved()` (SDC_USE_DATABASE_CURRENT) always returns the user's layout; HDR via DISPLAYCONFIG advanced-color
get/set). `DisplayOptionsService` applies on TV mode on, restores on off (windows move 2 s later), exit, and at
start if `state.json` `displaysChanged`/`hdrTurnedOn` survived a crash. While the TV is main, the old main display
stays the desk main (`DeskMainId`). Desk screens off requires automatic detection (validator). **More TVs + waking** (Core/Tv/TvControl.cs parsers, tested;
Platform/Tv/TvControl.cs): `TvDetection.Roku` (ECP http :8060, `PcInputId` = app id like tvinput.hdmi1),
`LgWebOs` (SSAP wss :3001, pairing key `LgClientKey`, TV certificate pinned on first pairing `LgCertificate`;
experimental, untested), `Cec` (libCEC cec-client "pow 0" = on/standby; "on 0" + "as" to wake; experimental).
Xbox button `TriggerActions.WakeTv` → `ITvRemote.WakeAndSwitchAsync` (Wake-on-LAN with `Tv.MacAddress` from ARP via
"Find", ADB KEYCODE_WAKEUP, then `am start -d content://android.media.tv/passthrough/<AdbSwitchInputId>`; the
owner's TV lists its PC input as ...TvPassThroughService/HW15 = their PcInputId 15). --selftest shows the wake setup. **PlayStation controllers** (`Controller.PlayStationButton`, default on): `Platform/Input/HidPads`
reads Sony HID devices (shared, read-only; rescan 5 s; non-Sony paths cached) and `Core/Input/PlayStationReports`
finds the PS bit (DS4/DualSense, USB/BT report kinds, tested); PS button = Xbox button, counts as a connected controller. **Controller navigation** (`Ui/ControllerNavigator`): while one of
the app's windows is active and no game runs, D-pad/left stick move focus (directional, falls back to next/previous),
A/✕ invokes the focused button, B/○ closes the window (`NavButtons`, `XInputNav`, `PlayStationReports.Nav`,
`NavRepeater`, tested). **Screen readers**: UiKit names every control, links field rows to their label (LabeledBy)
and hint (HelpText); toasts are assertive live regions. **Support** (`SupportTools`, Core `Diagnostics/Support.cs`, tested):
export/import settings (import goes through the upgrade + validator), bug-report zip (`--bug-report <zip>` or
Settings → General) with `Redactor` (IPs, MACs, TV name, screen IDs, user name, old window titles, keys; program names
and folder paths kept), opt-in daily update check (`General.CheckForUpdates`, GitHub releases/latest, generic
User-Agent, release page URL must be this repo's) → toast + tray "Get version X…". **Structure**: `BridgeController` partials = `.cs` (detection,
TV mode, actions, state), `.Windows.cs` (moves, events, keep-active), `.Home.cs` (console home, loading screens, back
from a game, game launchers), `.Sound.cs`, `.Session.cs` (pause, sleep); separate classes with explicit inputs:
`FullResolutionService`, `DisplayOptionsService`, `UndoChanges`, `SupportTools`. **Translations** (gettext-style, Core `Localization`, tested): the English
text is the key; `Tr()` is applied in UiKit (cards, rows, switches, choices, buttons, muted/body text), Actions and
Appearance pages, tray menu, page names, setup steps, notifications and the default loading-screen texts. Files:
`lang\<code>.json` next to the exe or in %APPDATA%\PlayBridge\lang; `General.Language` ("" = Windows'
language). `--export-strings <file> [--language xx]` renders every window offscreen and writes all texts seen
(check it for device names before sharing: the Sound page lists real outputs); `--render-ui … --language xx`.
New UI text: pass it through the kit (or `Tr`), and use `Tr("… {0} …", value)` for texts with values. Skipped by the owner: status page, several TVs/rooms.

## Smoothness, loading screen and controller work (2026-12-03, owner's picks)

**Watchers** (`BridgeController.Windows.cs`): `Every(name, active, idle, wanted, needsWindows, tick)` — runs only when
`wanted()`, reads the windows off the UI thread first (`RefreshSnapAsync` → `Snapshot`, reused for 200 ms by `Snap()`;
`InvalidateSnap()` on moves, window events, TV mode, display/TV-setting changes; a reading started before an
invalidation is thrown away), uses the `idle` interval while TV mode is off (`UpdateWatcherPace`), never overlaps
itself, logs ticks >50 ms on the UI thread and window readings >250 ms (`slow check: …`, once a minute each).
**TV check pace** (`Core/Tv/CheckPace`, tested): 3 s, 1 s for 15 s after the Xbox button, a status change or a wake;
`HurryChecks(checkNow)` also releases `_checkNow` so the loop checks at once. **Admin programs**:
`Platform/Processes/ProcessElevation` (token elevation; access denied = elevated); a failed move of an elevated
program's window → `_cantMove` (not retried) + one toast per program. **TV main screen per game**:
`Games.TvMainExes` (per-program option `TvMain`), `WatchTvMainGames` polls process names every 0.5 s in TV mode
(`SafeProcess.RunningExeNames`, off the UI thread) → `DisplayOptionsService.ApplyForGame`/`RestoreAfterGame` (only
when the TV isn't main for all of TV mode). **Decisions**: `ActionPlan.Summary`/`DoesSomething`; `RunTrigger` returns
the plan, the tray menu shows `StatusWithAge` and `LastDecision`. **Loading screen (phase 7 done)**: `TvSplashWindow`
= LightSweepEta design (sweep = RelativeTransform of the title's gradient, keyframes 5.5 s/3.6 s; bar + "About n s
left" from `Core/Launchers/LoadingEta`, tested: median of the last 7 times in `state.json`
`HomeStartSeconds`/`HomeReturnSeconds`, learned only when the home really appeared and the start didn't time out).
**Controllers**: `GuideSources.Read` (Core, tested) — player 1 only by default (`Controller.AnyControllerButton`
off): first connected XInput slot, else the first-connected HID pad; `Controllers.ReadGuide` gives per-slot states,
`Rumble(slot)` (XInputSetState, `Controller.RumbleOnButton`, only when the plan `DoesSomething`).
`Platform/Input/HidPads` (was PlayStationPads) also reads the Switch Pro Controller (`Core/Input/NintendoReports`:
0x3F basic / 0x30 full report, Home = 0x10; experimental, untested on hardware; USB only after Steam's handshake —
the app never writes to controllers). GameInput / Windows.Gaming.Input were not used: neither exposes the
Guide/Home button. Publish uses ReadyToRun. The settings search index is built when the search box gets focus.

## Robustness pass (2026-12-05, owner's picks)

`TvPresenceMachine` is created once; `ConfigureDetection` only calls `UseOptions` (a new machine forgot the visit:
TV mode stuck on, console home re-opened). The console home is never moved/restarted while a game runs; when the TV
leaves during a game, `_closeHomeAfterGame` (`ActionPlan.CloseHomeAfterGame`) sends it to the tray when the game ends.
Playnite: `IConsoleHome` takes a `TvScreenSpot(Index, IsMain)`; when the TV is the main display `fullscreenConfig.json`
gets `UsePrimaryDisplay = true` (index-proof), else `Monitor` = index. Restarts run behind the loading screen
(`ShowSplash(restart: true)`, not learned from). Browsers (`Sound/Browsers.Known`, settings v3): F5 only after
`SoundCheck` finds the sound stayed behind (2 s), switch `Sound.ReloadBrowserTabs` (default on). **Questions**
(`BridgeController.Questions.cs`, `UserQuestion`): a queue shown one at a time when no game runs and no loading screen
shows; in TV mode centred on the TV and focused (`PromptWindow.ShowOnTv`, controller answers; keep-active messages
paused meanwhile, focus back to the console home after); else bottom-right at the desk. Used by full resolution and
the **launcher suggestion** (`Core/Games/LauncherGuess`: another exe of the same game (`GameCatalog.SameGame`) opens
a TV window 1–60 s after the first → "Is X a game launcher?"; "No" kept in `state.json` `launcherSuggestionsDeclined`;
"Yes" goes through `BridgeController.ChangeSettingsVia` = `App.ChangeSettings`). Exit: `adb kill-server` only when
`adb devices` lists no other device than ours (`AdbTvOutput.DeviceSerials`).
**Disconnect the TV while TV mode is off** (`Tv.DisconnectOutsideTvMode`, default off, needs automatic detection —
the owner's request: windows dragged near the dark TV jumped to its 300 % scaling): `DisplayTopology.Disconnect`
(other paths kept, modes renumbered, not saved; refused when the TV is alone; when it is main, `DeskWithoutTv.Shift` moves the desk main screen to 0,0 in the same change),
`DisplayOptionsService.DisconnectTv`/`ReconnectTv` (`displaysChanged` set first: crash-safe), watcher in
`BridgeController.Disconnect.cs` (every 2 s, rule `Core/Tv/TvDisconnect.WhyNot`, tested: only when the last check says
off/other input, 5 s after TV mode off, no console home/game on the TV; at most every 30 s, 5 min after a failure;
also takes it out again when Windows re-adds it). The Xbox button's wake holds it connected (`KeepTvConnected("wake")`)
and re-sends wake + input switch up to 3× (5 s apart) until the TV shows the PC (a waking TV dropped the first HDMI key). Back on TV mode on (`Apply` → `DisplayChange.TvBack` → screens
settle wait), the setup and Settings' TV/Sound pages (`KeepTvConnected(who, keep)`, via `SettingsWindow`'s `pageShowing`, called before a page is built), pause, setting off, exit.

## Retry until it is true (2026-12-22, after a 10-agent review)

Shared cause of most findings: an action ran once and was assumed to have worked. Now the wanted state is kept and
compared with the real one, with a limit. None of this has been tried on the owner's TV yet.
- **state.json**: `JsonFileStore.Update` / `BridgeController.Remember` (load, change, save as one step). When it can't
  be written, the in-memory copy decides and it is logged.
- **Displays**: `DisplayOptionsService` keeps what still has to be put back and retries (`Core/Tv/RetryPace`, tested) from
  watchers in `BridgeController.TvMain.cs`, also at unlock; options for a TV that appears late are applied then.
- **Console home**: every open/close/restart goes through `HomeTurn` → `Core/Launchers/HomeTurns` (tested): one at a time,
  the newest wish runs next, long work asks `Wanted` after each wait. Never call `IConsoleHome` directly. `WatchHome`
  does nothing until `_screensReady`. One main window on the TV = all is well.
- **Sound check**: `EveryAsync`, only in TV mode or with a move to check; `Core/Sound/RestartWatch` (tested).
- **Focus**: pages are rebuilt after a choice; use `FocusKeeper.Around` for a rebuild and `UiKit.NameWithState` for a
  control whose spoken name holds its state (the AutomationId must not).
- **Setup and Settings are never open together**; app-made changes go through `App.ChangeSettings` (also into the open
  setup's draft).
- **Import** asks about programs the file would start (`ImportedPrograms`, tested): add every new "path to a program"
  setting there. `IsExePath` refuses network paths.

## Behaviour to port (from the AHK script)

Watchers: TV presence 3 s (always); Guide button 100 ms (always); sound follows windows 1 s; console home on the right
screen 2 s; its other windows (overlay, splash, dialogs) → TV 250 ms; game-folder windows → TV 750 ms; new window →
games to TV (TV mode on) or TV → desk (TV mode off); window activated → fake WM_ACTIVATEAPP/ACTIVATE/SETFOCUS to the
TV game/Playnite so they keep reading the controller.

Decision tree (TV detection):
```
every 3 s: ping TV
  no answer once → ignore; twice → "PC not shown"
  answers → ADB: the app in front (`AdbTvOutput.FrontLine`: its name differs per Android version, and only while `mWakefulness` isn't Asleep: in standby Android 14 still lists the last app as `ResumedActivity:`) contains the input viewer AND secure setting
            tcl_sys_tv_input_current_device_id == <PC input id> ?
     can't ask → change nothing (reconnect adb max every 30 s)
     yes → TV mode ON (unless user switched it off during this visit)
           just switched to the PC + controller connected + no game running → start/switch/focus console home
     no  → TV mode on by hand: stays while TV answers; otherwise after 10 s: TV mode OFF
           (TV windows back to their desk spots, sound back to desk, console home → closed to tray unless a game runs)
Xbox button: TV off → nothing; else TV mode on; no game running → console home (start/switch/front)
```
TV mode OFF = only watch (TV + Xbox button); exception: a *new* window that opens on the TV goes to the desk.

Window positions: saved before a window leaves a side ("tv"/"desk") as monitor hardware ID + offset + size +
maximised, per hwnd in memory and per exe on disk; restored on return. Never use `DISPLAYn` (Windows reshuffles them).

Playnite specifics: start/switch/focus via `Playnite.FullscreenApp.exe` (its own pipe); write `Monitor` index + start
filter preset into `fullscreenConfig.json` while FS is closed; restart (don't move) when on the wrong screen because its
menus follow the configured monitor; close to tray = close FS + `Playnite.DesktopApp.exe --startclosedtotray
--hidesplashscreen`; overlay window = topmost + layered + untitled + screen-sized.

## Key decisions (and why)

- **Not a Windows service**: services run in session 0 and can't touch the desktop, windows, hotkeys or tray.
- **HDMI can't tell if the TV shows the PC** (TV keeps HPD/EDID alive; no DDC/CI on the tested TV). **Ping** tells
  on/off; **ADB over network** tells the input (survives power cycles, stays authorised).
- **No DisplayFusion (or other paid tool) dependency**: its triggers are stored obfuscated, Pro-only, and Windows
  APIs do the same job. README lists DisplayFusion/PersistentWindows/FancyZones options that can conflict.
- **Per-app audio**, not switching the system default, so desk and TV can play different sound. Firefox only moves
  its stream on a new stream → reload active tab (F5) after a switch.
- **"All visible windows on the TV" rule** for sound, so a browser with windows on both screens keeps sound at the desk.
- **Desk main screen stays the Windows main display**; console home and games are moved to the TV.
- **Console home opens only with a controller connected** when the TV switches to the PC, never over a running game;
  hotkey/tray toggle never start it.
- **Background controller for Playnite**: it ignores input while inactive (`StandardProcessingEnabled = IsActive`);
  fake activation messages make it work.

## Gotchas learned the hard way

- A blocking ICMP DllCall hung the whole AHK script → every check must be async with a timeout.
- Moving a maximised window = restore + maximise = Windows **activates** it → never while the Playnite overlay is open.
- Per-app sound (`SetPersistedDefaultAudioEndpoint`, vtable slot 25) returns **E_INVALIDARG for processes without an
  audio session** (e.g. Firefox: only 1 of ~13 processes accepts). A program counts as routed when ≥1 process accepted;
  otherwise retry next tick. Windows persists the choice per program, so later processes follow it.
- **Windows accepting a per-app sound setting ≠ the sound moved.** Already-open outputs often don't follow
  (XAudio2 2.7 games like LEGO City Undercover, Firefox); they pick up the setting when they (re)start, because
  Windows remembers it per program. So: after each move the app checks the program's *active* sessions
  (`AudioDevices.SessionsByProcess`, `SoundCheck`) and tells the user to restart it if it stayed put; a restart of a
  program set to the TV is checked too (if it still opens elsewhere, it ignores per-app sound). Idle sessions don't
  count: XAudio2 2.7 keeps an idle session on every output. Programs that aren't running keep their TV setting in
  Windows, so they stay in `soundOnTv` until they are sent back while running.
- **Games on the 300 % TV see a scaled-down screen** when they aren't per-monitor DPI aware (LEGO City Undercover is
  "system aware" at the main display's 100 % → it saw the TV as 1280×720: no 4K, blurry). Fix: Windows' per-program
  compat flag `HIGHDPIAWARE` (HKCU `…\AppCompatFlags\Layers`, = "Override high DPI scaling: Application"), from the
  game's next start. `Games.FullResolution` = Off / Ask (default: `Ui/PromptWindow`, answers "no" kept in `state.json`
  `fullResolutionDeclined`) / Automatic; records changed games in `fullResolutionExes`, removes only those when Off. Probes that
  measure windows must be per-monitor DPI aware themselves, or Windows scales what they read too.
- .NET file-based scripts (`dotnet run x.cs`) disable built-in COM: add `#:property PublishAot=false` and
  `#:property BuiltInComInteropSupport=true` to probes that touch audio.
- App uses WinForms only for `NotifyIcon`: its implicit usings are removed in the csproj (Application/Button clash),
  XAML windows need `x:ClassModifier="internal"`, WFO0003 is suppressed (DPI stays in app.manifest for WPF).
- WPF has no letter-spacing: headings use `Text.Spaced()` (thin spaces). Fonts are still Segoe UI; Space Grotesk/Inter
  get bundled with the settings window (phase 5).
- **The TV runs at 300 % scaling, the desks at 100 %.** Moving a WPF window across screens triggers a DPI change
  and WPF rescales it (the TV loading screen became 3× the TV, across every screen). Always place our own windows
  with `WindowPlacement.SetBounds` (sets, reads back, sets again) before showing them. Windows also reorders the
  screen list when the TV turns on (TV was index 1, then 2): always look the index up at the moment it's needed.
- Never name a type `ThemeMode` or `Trigger` in Core: WPF has `System.Windows.ThemeMode`, `Window.ThemeMode` and
  `System.Windows.Trigger` (hence `ColorMode`, `ActionTrigger`).
- Never initialise a timestamp to `TimeSpan.MinValue`: `now - MinValue` overflows (it killed the Guide loop once).
  Use `TimeSpan?`. Background loops catch, log (throttled) and continue.
- WPF projects don't include `System.IO` in implicit usings (`Path` clashes with `System.Windows.Shapes.Path`).
- Playnite rewrites `config.json`/`fullscreenConfig.json` on exit → edit them only while it is closed.
- Windows PowerShell 5.1 reads BOM-less UTF-8 as ANSI (`Get-Content -Raw` → "×" becomes "Ã—") → edit files with
  the Edit tool or `[IO.File]::ReadAllText(path, [Text.Encoding]::UTF8)`; never round-trip through `Get-Content`.
  Commit messages with apostrophes: `git commit -F <file>`.
- Steam may take the Guide button while it runs (Steam setting "Guide button focuses Steam").
- **Deadlock (froze the app after display changes, 2026-12-02):** .NET's SystemEvents thread hands every event to
  the subscriber's SynchronizationContext with a *synchronous* Send. The UI thread reading window titles with
  GetWindowText sends WM_GETTEXT to that thread's hidden window and waits → both wait forever. Fixes: subscribe to
  SystemEvents without the UI context (`WithoutUiContext` in `BridgeController.Session.cs`, handlers BeginInvoke),
  and `User32.GetWindowText` is bound to `InternalGetWindowText` (never sends a message). Never call anything that
  sends a message to another thread's window from the UI thread without a timeout.
- **Android "open input" link needs the TV's own live-TV app.** The owner disabled it (another launcher shows the
  inputs, and its input screen isn't exported), so `content://android.media.tv/passthrough/…` doesn't resolve.
  Fallback in `AdbRemote.WakeAndSwitchAsync`: the input's `hdmi_port` from `dumpsys tv_input`
  (`AndroidTvInputs.HdmiPort`) → `input keyevent KEYCODE_TV_INPUT_HDMI_n` (HW15 = HDMI 1 on the owner's TV).
  The wake also runs while TV mode is still on when the detection knows the TV is on another input
  (`ActionContext.TvInputKnown`).
- **Programs remember their window size in pixels.** While the TV (300 %) is the main display every program opens
  there; one closed on the TV reopens 3× too big on a 100 % desk screen, spread over several screens. New non-game
  windows bigger than their desk screen's work area (+32 px border slack, not maximised) are fitted into it
  (`WindowRules.IsTooBigForItsScreen`, `NewWindowAction.FitToScreen`, `MovePlanner.FitToScreen`, tested).
- **A screen output's device list remembers old monitors** (2026-12-05, 1.0.7): `EnumDisplayDevices(@"\\.\DISPLAYn")`
  also lists monitors it drove before; after the TV was disconnected the TV came first under the output now driving
  a desk screen, so that desk screen was "the TV". `ScreenReader` names screens from `DisplayTopology.MonitorBySource`
  (QueryDisplayConfig source GDI name → target), falling back to the *active* monitor only.
- **Programs started while the TV is the main display keep its 300 % scaling** (2026-12-08): Playnite starts Steam to
  launch a Steam game; Steam then stays 3× at the desk (minimum window 3030×1800, FancyZones can't snap it) until it
  restarts. Prevention (`BridgeController.TvScale.cs`, `Core/Tv/SteamFirst`, tested): when TV mode is about to make
  the TV main and Steam isn't running, `steam.exe -silent` starts first and the TV becomes main once steamwebhelper.exe
  has run 3 s (max 20 s; `_screensReady` covers the wait). Fallback: `DisplayOptionsService` records the TV-main period
  (`TakeTvMainPeriod`), `TvMainScale.StartedDuring` checks steam.exe's start time, and at TV mode off the app asks to
  restart Steam (`SteamClient`: `-shutdown`, wait, `-silent`).
- **Never inject a key *press* to get the foreground** (2026-12-16): `WindowCommands.Activate` tapped Alt (down+up)
  when `SetForegroundWindow` was refused. The press reached the game in front and, with the Playnite Overlay
  (PlayniteGameOverlay: its shortcut is Alt+`, it focuses itself), acted like Alt+Tab. Now only an Alt *release*
  (what AutoHotkey's WinActivate does). Satellite windows are focused per `SatelliteFocus.Wanted` (Core, tested):
  the overlay always, others never over a game that has the keyboard.
- **The unsaved "TV is main" layout doesn't survive a display re-read** (2026-12-16, seen in the owner's log: TV at
  0,0, later at -3840,0 with no restore logged, after Dolphin started): Windows reloads its saved layout on a mode
  change. `BridgeController.TvMain.cs` + `Core/Tv/TvMainGuard` (tested) re-apply it (loss must last 1.5 s, max 3 per
  2 min); `Core/Windows/PutBackLimit` (tested) stops moving a window that left the TV 3× in 30 s. Not yet tried on
  the owner's TV.
- **Black screen in an emulator: read the emulator's own log first** (2026-12-16): an Eden "black screen" was the game
  itself panicking 10 s after boot (`Userspace PANIC` in `nn::fs::ReadFile`, `%APPDATA%\Eden\log\eden_log.txt`; Eden
  keeps only the last 2 runs). The same game ran fine the next start. Eden goes borderless fullscreen on the screen its
  window is on and moves itself back when moved (`PutBackLimit` now stops after 3).
- **"On the TV" doesn't mean it fills the TV** (2026-12-21): `MonitorFromWindow` answers with the screen holding most
  of a window, so Playnite half across two screens counted as fine. `Core/Launchers/HomeFill` (tested) puts a home with
  `AlwaysFullScreen` back to the TV's bounds; the log has "Playnite's window appeared: WxH at x,y". Why Playnite opens
  crooked isn't proven (suspect: the switch to 300 % scaling just before it starts). Not yet tried on the owner's TV.
- **Never keep the console home "active" behind a game** (2026-12-19, `WindowRules.KeepActiveTargets`): Playnite then
  drops some button releases for its plugins, and Menu alone opened the overlay (it believed View was still held).
- WPF ignores `Window.Opacity` unless the window was created with AllowsTransparency: the TV loading screen fades
  with `SetLayeredWindowAttributes` (`WindowPlacement.SetAlpha`, fallback: content opacity). It waits 0.7 s after the
  console home's window appears (WPF apps show a white frame first), then fades 0.45 s.
