# Contributing

Thanks for helping! Bug reports, TV reports (especially Roku, LG webOS and HDMI-CEC), translations and pull requests
are all welcome.

## Reporting a bug

Use the [bug report form](https://github.com/jwlei/pc-tv-console-bridge/issues/new/choose) and attach the file from
Settings → General → **Save a bug report file…** (or `PcTvConsoleBridge.exe --bug-report report.zip`). It contains the
self-test, logs and settings with IP and network addresses, the TV's name, screen IDs, your user name, window titles
and keys removed; program names and folder paths stay. Have a look before you attach it.

Security problems: privately, see [SECURITY.md](SECURITY.md).

## How the code is organised

| Project | What | Tests |
|---|---|---|
| `src/PcTvConsoleBridge.Core` | All decisions, without Windows APIs: TV presence, actions, window rules, sound plans, placements, settings + upgrades, parsers for TV answers and controller reports, redaction, translations. | `tests/PcTvConsoleBridge.Core.Tests` (xUnit) |
| `src/PcTvConsoleBridge.Platform` | Thin Windows layer: screens, windows, display configuration, per-app sound, XInput and PlayStation HID, ADB / Roku / LG / CEC, processes. | by hand (`--selftest`) |
| `src/PcTvConsoleBridge.App` | The WPF tray app: `BridgeController` (partials per area) and services, the UI (`Ui/`, built from `UiKit`). | `--render-ui <folder>` draws every window to PNG |

Guidelines:

- **Decisions go in Core with a test**; the platform layer reads Windows and applies what Core decided.
- The build treats warnings as errors (`latest-recommended` analyzers). Package versions live in
  `Directory.Packages.props`; GitHub Actions are pinned to commit SHAs.
- **Security**: never start a process through a shell (`SafeProcess`, arguments one by one), validate everything that
  comes from settings or from the TV, give every external call a timeout, write files atomically, never log what the
  user types or window titles.
- **Settings**: a renamed or reshaped setting needs a step in `SettingsMigrations` (with a test).
- **UI text** goes through the UI kit or `Localization.Tr(...)` so it can be translated; texts with values use
  `Tr("Starting {0}", name)`.
- Look at your UI change: `PcTvConsoleBridge.exe --render-ui out` and open the PNG files.

## Building and testing

```powershell
dotnet build PcTvConsoleBridge.slnx -c Release
dotnet test tests/PcTvConsoleBridge.Core.Tests -c Release --filter "FullyQualifiedName~<TestClass>"
```

## Translations

`PcTvConsoleBridge.exe --export-strings xx.json` writes every text with an empty translation. Fill them in (keep
`{0}` placeholders and leave out anything that is a device or program name), save it as `lang/<code>.json` and open a
pull request.
