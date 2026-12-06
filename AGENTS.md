# Slicer Profile Manager

- Keep the single-file Windows GUI executable and its in-app updater working.
- Deletion must never require retaining a backup. Saved backup deletion must not create another backup or alter live presets.
- Orca-only management must not require a Flash Studio source folder.
- Run `dotnet run --project CoreTests.csproj -c Release` for changes to profile or update logic.
- Windows GUI and updater tests run in `.github/workflows/build-release.yml`.
- Source changes are built on every push. Successful main builds publish a release used by Update app. Do not upload a separate hand-built release that bypasses these checks.
- Keep release executable name `SlicerProfileManager.exe` and update manifest schema stable.
- Never put credentials, user profile data or local backup files in the repository.
