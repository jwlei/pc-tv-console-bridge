# Security policy

## Reporting a problem

Please report security problems **privately** through GitHub:
**Security** tab → **Report a vulnerability** on this repository. Don't open a public issue for them.

You'll get an answer within a week. Fixes go into the next release, and the advisory credits you unless you
prefer otherwise.

## What the app does and doesn't do

- Runs with your normal user rights. It never asks for administrator rights and installs no service or driver.
- Opens no network port itself and sends no telemetry. Its network traffic goes only to the one TV address you set
  (ping, and ADB / Roku / LG depending on the detection method), Wake-on-LAN on the local network, and — only when
  you turn on the update check — one request a day to GitHub's API for the latest release. ADB detection uses
  Google's `adb.exe`, which runs a small background service that listens on this PC only (127.0.0.1:5037); the app
  stops it when it exits (Settings → TV, on by default).
- Starts programs only from paths you configured, without a command shell, and passes each argument separately.
- Stores settings and logs under `%APPDATA%\PcTvConsoleBridge`. Logs record decisions and program names, never what
  you type or window titles (which can contain private document or page names).
- Release builds are made by GitHub Actions from this repository's code (`.github/workflows/release.yml`) and come
  with SHA-256 checksums (`SHA256SUMS.txt`) and a GitHub build attestation
  (`gh attestation verify <file> --repo jwlei/pc-tv-console-bridge`).

## Supported versions

Only the latest release gets security fixes.

## Trust boundaries

- **The TV**: answers from it (ADB output, Roku XML, LG JSON) are parsed defensively; nothing from them is run.
  Commands sent to the TV are fixed; the only value in them (the PC's input ID) is validated and URL-encoded.
  The LG TV's certificate is pinned at pairing.
- **Settings file**: whoever can change `settings.json` can make the app start a program (the console home). It
  belongs to your Windows account, like the app.
- **ADB**: allowing this PC on an Android TV gives it developer-level control of the TV. Revoke it in the TV's
  developer options when you stop using the app.

