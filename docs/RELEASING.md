# Releasing

1. Update `CHANGELOG.md` (move "Unreleased" under the new version and date) and `<Version>` in
   `Directory.Build.props`.
2. Commit, then tag and push the tag:

   ```powershell
   git tag v1.0.0
   git push origin v1.0.0
   ```

3. The **Release** workflow (`.github/workflows/release.yml`) tests, builds the single-file exe for `win-x64` and
   `win-arm64` with that version, attests both builds (GitHub build provenance), writes `SHA256SUMS.txt` and
   creates the GitHub release with all three files.
4. Optional: upload the exe to [VirusTotal](https://www.virustotal.com/) and add the link to the release notes. A
   new, unsigned exe that watches windows and reads controllers is sometimes flagged by heuristics; the link lets
   users see the result. (Uploading publishes the file to VirusTotal's partners, so do it only for public releases.)

## Code signing

Unsigned releases make Windows SmartScreen warn about an "unrecognised app". Free signing for open-source projects:

1. Apply at the [SignPath Foundation](https://signpath.org/) (open-source license, public repository, releases built
   by CI — all true for this project).
2. When accepted, add their GitHub action in `release.yml` where the "Code signing" comment is, **before** the
   attestation step, so the attested file is the signed one. Store the API token as a repository secret, never in
   the workflow file.
3. Alternatively, Azure Trusted Signing (paid, needs an identity check).

## Checks before tagging

- CI and CodeQL are green on `main`.
- `PcTvConsoleBridge.exe --selftest` on a real setup.
- No personal data in the repository (IPs, host names, hardware IDs, user paths).
