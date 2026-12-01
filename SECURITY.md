# Security policy

## Reporting a problem

Please report security problems **privately** through GitHub:
**Security** tab → **Report a vulnerability** on this repository. Don't open a public issue for them.

You'll get an answer within a week. Fixes go into the next release, and the advisory credits you unless you
prefer otherwise.

## What the app does and doesn't do

- Runs with your normal user rights. It never asks for administrator rights and installs no service or driver.
- Opens no network port and sends no telemetry. Its only network traffic is a ping and an ADB connection to
  the one TV address you set.
- Starts programs only from paths you configured, without a command shell, and passes each argument separately.
- Stores settings and logs under `%APPDATA%\PcTvConsoleBridge`. Logs record decisions, never what you type.
- Release builds are made by GitHub Actions from this repository's code and come with SHA-256 checksums and a
  GitHub build attestation (`gh attestation verify <file> --repo jwlei/pc-tv-console-bridge`).

## Supported versions

Only the latest release gets security fixes.
