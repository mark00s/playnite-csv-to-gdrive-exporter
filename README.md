# Library CSV Exporter (Playnite plugin)

Exports your whole Playnite library (Steam, Epic, GOG, manual entries, ...) to `playnite-library.csv`,
one row per owned copy, so an external assistant can read it from a Google Drive synced folder.
Read-only towards Playnite; no network access. Column contract: [docs/csv-schema.md](docs/csv-schema.md).

## Prerequisites

- [.NET SDK](https://dotnet.microsoft.com/download) (any recent version, e.g. `winget install Microsoft.DotNet.SDK.10`). **No Visual Studio needed.**
  No .NET Framework Developer Pack needed either (reference assemblies come from NuGet).
- Playnite installed, shipping `Playnite.SDK.dll` 6.19 or newer (right-click the DLL in the Playnite folder > *Properties > Details*).
  The plugin is built against PlayniteSDK 6.19.0 and will not load in an older Playnite.

## Build

```powershell
dotnet build -c Release
```

Output: `src/LibraryCsvExporter/bin/Release/` (`LibraryCsvExporter.dll`, `extension.yaml`, `icon.png`).

Tests (CSV escaping, formatting, atomic write; no Playnite needed):

```powershell
dotnet test -c Release
```

## Install for development

1. Playnite: *Settings > For developers* (older versions: *Add-ons > Settings > For developers*).
2. Under *External extensions*, add the full path of `src\LibraryCsvExporter\bin\Release`.
3. Restart Playnite. The plugin appears under *Add-ons > Installed > Generic*.

## Package a `.pext`

```powershell
& "$env:LOCALAPPDATA\Playnite\Toolbox.exe" pack "src\LibraryCsvExporter\bin\Release" "dist"
```

(`Toolbox.exe pack <built-extension-folder> <target-folder>`; adjust the path if Playnite is installed elsewhere.)
Install the `.pext` by double-clicking it or dragging it onto Playnite.

## Release

1. Bump `Version` in `src/LibraryCsvExporter/extension.yaml` and `LibraryCsvExporter.csproj` (keep them equal).
2. In [CHANGELOG.md](CHANGELOG.md), move the `[Unreleased]` entries into a new `[X.Y.Z] - YYYY-MM-DD` section
   and update the compare links at the bottom. Commit.
3. Build into a clean folder (works while Playnite is running) and pack:
   ```powershell
   dotnet build src/LibraryCsvExporter/LibraryCsvExporter.csproj -c Release -o dist/build
   & "$env:LOCALAPPDATA\Playnite\Toolbox.exe" pack "$PWD\dist\build" "$PWD\dist"
   ```
4. Tag `vX.Y.Z`, push the tag, and create the GitHub release with the changelog section as notes and the `.pext` attached
   (e.g. `gh release create vX.Y.Z dist\*.pext --title vX.Y.Z --notes-file <section saved to a file>`).

## Configure

*Add-ons > Extension settings > Generic > Library CSV Exporter*:

- **Output folder**: defaults to `Documents\PlayniteExport`. Use *Browse...* to point it at your Google Drive synced folder.
  The file name is always `playnite-library.csv`; the previous export is kept as `playnite-library.previous.csv`.
  Tip: a Drive folder in *mirror* mode (real local files) is the safest target.
- **Export automatically after library update** (on by default; at most once per 5 minutes, a later update is exported at the end of the window).
- **Export on Playnite start if the last export is older than 24 hours** (on by default).

Manual export: *Main menu > Extensions > Library CSV Exporter > Export library to CSV*. A notification shows the result.

## Mark finished games

The CSV exports Playnite's **Completion Status** as-is; the plugin never sets it. To mark a game:
right-click it > *Set Completion Status* > e.g. *Completed* or *Beaten* (or edit the game > *Completion Status*).
Statuses can be renamed/added in *Library > Library manager > Completion statuses*; the CSV uses those names.

## Verify the CSV

1. Run a manual export and note the game count in the notification.
2. Open the file in Google Sheets (*File > Import > Upload*) or Excel (double-click).
   Polish diacritics (ą, ć, ę, ł, ń, ó, ś, ź, ż) must display correctly (the file is UTF-8 with BOM).
3. Row count (minus header) must equal the number of games in Playnite, including hidden ones.
4. Full checklist: [docs/manual-test.md](docs/manual-test.md). Example output: [samples/playnite-library.sample.csv](samples/playnite-library.sample.csv).

Logs: `%LOCALAPPDATA%\Playnite\extensions.log` (search for "Library CSV export").

## Repository

See [AGENTS.md](AGENTS.md) for the repo map and conventions, and [docs/architecture.md](docs/architecture.md) for the design.
