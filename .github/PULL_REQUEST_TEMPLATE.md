## What and why

## Checks

- [ ] Decisions are in Core with tests; `dotnet build -c Release` passes (warnings are errors)
- [ ] UI changes looked at with `--render-ui`, texts go through the UI kit or `Tr(...)`
- [ ] Renamed or reshaped settings have a step in `SettingsMigrations`
- [ ] No personal data (addresses, host names, hardware IDs, user paths) in the change
