# How PlayBridge is built and shipped

PlayBridge started as a personal AutoHotkey script that ran the author's TV every day. This page explains how it was
rewritten as a C#/.NET app, and how each version is tested and released. The README covers what the app does.

## From script to app, in phases

The script was the working reference. The rewrite replaced it one phase at a time, and each phase ended with a test
on a real TV:

1. Repository, solution, CI, license and a check that no personal data is committed.
2. The decision logic and its unit tests: when the TV counts as showing the PC, which window goes where, and where
   windows were before.
3. The Windows layer: screens, window moves and events, the controller's Guide button, per-app sound.
4. TV detectors and the tray menu, first in a **preview mode**. Preview mode only logged what it would do while the
   old script still did the work, so the two logs could be compared before the app took over.

Running the new code beside the old one, without letting it act, made each step safe to try on the machine that
was in daily use.

## Three projects, so the rules can be tested

| Project | Holds | Why it is separate |
|---|---|---|
| [`PcTvConsoleBridge.Core`](../src/PcTvConsoleBridge.Core) | Decisions only: TV state, window routing, sound and placement rules | It uses no Windows APIs, so every rule can be unit-tested |
| [`PcTvConsoleBridge.Platform`](../src/PcTvConsoleBridge.Platform) | A thin layer over Windows: screens, windows, controller, audio | It reads the system and applies the plans Core makes |
| [`PcTvConsoleBridge.App`](../src/PcTvConsoleBridge.App) | The WPF tray app, settings and the TV loading screen | User interface only |

Core works on snapshots (the windows and screens at one moment) and returns a plan of moves. The Platform layer
carries the plan out. The [Core tests](../tests/PcTvConsoleBridge.Core.Tests) (xUnit) can therefore cover the
hard cases, such as a TV that switches input while a game is starting, without a TV or a Windows session.

## Checks on every change

- **Build settings** in [`Directory.Build.props`](../Directory.Build.props): nullable reference types on, the
  recommended .NET analyzers, and warnings treated as errors.
- **One place for package versions** in [`Directory.Packages.props`](../Directory.Packages.props).
- **CI** ([`ci.yml`](../.github/workflows/ci.yml)) builds, tests and publishes the exe on every push to `main` and
  every pull request.
- **CodeQL** ([`codeql.yml`](../.github/workflows/codeql.yml)) runs GitHub's security and quality queries on each
  change and once a week.
- **Dependabot** proposes dependency updates. Every GitHub Action is pinned to a commit SHA, so a changed tag cannot
  change the build.
- **A self-test**: `PlayBridge.exe --selftest` checks a real setup read-only, and is part of the checks before each
  release.

## Releases

A release is a tag ([RELEASING.md](RELEASING.md)):

1. Move the "Unreleased" notes in [CHANGELOG.md](../CHANGELOG.md) under the new version, and set the version.
2. Push a tag such as `v1.0.11`.
3. The [Release workflow](../.github/workflows/release.yml) checks the tag's format, runs the tests and builds a
   single-file exe for x64 and ARM64 with that version.
4. It attests both builds (GitHub build provenance), writes `SHA256SUMS.txt` and creates the GitHub release.

Anyone can check that a download was built by this workflow from this repository:

```powershell
gh attestation verify PlayBridge-1.0.11-win-x64.exe --repo jwlei/pc-tv-console-bridge
```

Version 1.0.0 was released on 2026-12-03, and 1.0.11 on 2026-12-08. Each version's changes are in the changelog.

## Privacy rule

The app is built on the author's own TV and PC, but no addresses, host names, hardware IDs or paths from that setup
go into the repository. They live only in the user's own `settings.json`. The release checklist repeats this check.

## Not done yet

- **Code signing.** The exe is unsigned, so Windows SmartScreen warns on first start. The plan is the SignPath
  Foundation's free signing for open-source projects, added to the release workflow before the attestation step.
- **Other TVs.** Android TV is used every day. Roku, LG webOS and HDMI-CEC support are marked experimental until
  owners of those TVs report back.
