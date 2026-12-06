# Slicer Profile Manager

A standalone Windows GUI for selecting Flash Studio / Orca-Flashforge presets and copying them to OrcaSlicer.

[Download the latest executable](https://github.com/SamMarg/slicer-profile-manager/releases/latest/download/SlicerProfileManager.exe) · [Builds](https://github.com/SamMarg/slicer-profile-manager/actions) · [Releases](https://github.com/SamMarg/slicer-profile-manager/releases)

Windows 10/11 with .NET Framework 4.8. No installer, Python, CMD launcher, GitHub token, or administrator access is required for normal use.

## Copy presets

Open each slicer once to finish setup. Launch the manager, choose the source/destination account, and check the presets to copy. Close both slicers before applying changes.

- Finds standard profile folders, registered installations and discoverable portable profiles. Browse handles custom locations.
- Shows custom presets and selected/referenced printers first. Other built-ins are behind an opt-in filter, with nothing selected automatically.
- Groups related print/filament presets under printers; clicking a preset shows its source, inheritance chain, compatibility and effective values.
- Preview shows the exact selected presets, name conflicts and destination paths. Keep both adds a suffix only for a conflict. Replace user cannot replace a system definition.
- Includes inherited settings without copying unrelated parent profiles.

To replace an Orca system filament, select one source filament, click **Replace system filament**, then choose the exact destination. Review the value differences before applying. Orca identifiers and, by default, printer compatibility stay intact. Vendor updates can regenerate cached system definitions.

## Clear actions

| Action | Scope | Saved backup |
| --- | --- | --- |
| Copy selected | Checked source presets → chosen Orca account | Automatic |
| Replace system filament | One explicitly chosen cached definition | Automatic |
| Delete selected | Checked Orca user presets in the chosen account | Optional; off by default |
| Remove earlier imports | `[Flash Studio…]` presets across Orca accounts | Optional; off by default |
| Delete all user presets | Printer, print and filament files across all Orca accounts | Optional; off by default |
| Reset system cache | Orca cached vendor definitions | Optional; off by default |
| Create full backup | User presets across accounts plus system cache | Creates one snapshot |
| Restore selected backup | Exact files represented by that backup | Optional in preview |
| Delete selected backups | Only selected saved backup folders | None |
| Clear all backups | All saved backup folders | None |

Deleting presets does not require keeping a saved backup. **Save a backup first** is an explicit unchecked option in deletion previews. Backup deletion never creates a replacement backup and never modifies live slicer presets. Temporary rollback data used while a file operation is running is removed after a successful operation without a saved backup.

Orca management works without a Flash Studio installation or source folder. Backup cleanup also works without any live profiles. Profile operations do not touch global configuration files or cloud login tokens.

Backups: `%APPDATA%\SlicerProfileManager\Backups`.

## Update the app

Click **Update app**. The app checks this repository's latest tested release, downloads the executable and verifies its SHA-256, size and version. After confirmation it closes, replaces the same executable and restarts. A staged copy of the new executable performs replacement after the old process exits; no CMD or PowerShell updater is needed.

The original executable remains in place if download or verification fails. Replacement is atomic, and a failure to launch the replacement triggers restoration of the previous executable. Store the app in a writable folder such as Downloads or a personal tools folder. Slicer profiles are not changed by an app update.

## Builds and development

Every push builds and tests the Windows executable. Successful pushes to `main` automatically publish a versioned GitHub release containing the executable, `update.json`, and `SHA256SUMS.txt`. Pull requests build and test without publishing.

```powershell
# Build on Windows with a .NET SDK
./build.ps1 -Version 3.1.0.0 -Output out

# Portable backend tests
 dotnet run --project CoreTests.csproj -c Release

# Windows GUI and real executable replacement tests
 dotnet build tests/GuiSmokeTests.csproj -c Release -o smoke
 $env:SPM_TEST_EXE = Join-Path $PWD 'out/SlicerProfileManager.exe'
 ./smoke/GuiSmokeTests.exe
```

The Windows checks exercise Orca-only management, grouping and selection, optional deletion backups, copy/system replacement previews, and a real staged executable replacement/restart inside a disposable test folder. Backend tests cover selection scope, inheritance, name/reference mapping, file identity, backup deletion, rollback/restore, update metadata validation, checksum checks and replacement rollback.

Compatibility grouping uses explicit printer lists and simple `printer_model` equality. Complex slicer expressions are not executed; presets with unconfirmed associations remain available under Shared / unassigned. Cloud/device connections, unsaved edits and project files are not migrated. Review printer G-code before the first print.
