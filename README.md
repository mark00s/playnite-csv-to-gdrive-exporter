# Library CSV Exporter (Playnite plugin)

Exports your whole Playnite library (Steam, Epic, GOG, manual entries, ...) to `playnite-library.csv`,
one row per owned copy, so an external assistant can read it from Google Drive: either through a folder synced by
Google Drive for desktop, or by uploading it directly (optional, sign-in in the browser).
Read-only towards Playnite; network access only for the optional Google Drive upload. Column contract: [docs/csv-schema.md](docs/csv-schema.md).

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

The built-in Google OAuth client is injected at build time from two environment variables (never committed):

```powershell
$env:LIBRARY_CSV_GOOGLE_CLIENT_ID = "<id>.apps.googleusercontent.com"
$env:LIBRARY_CSV_GOOGLE_CLIENT_SECRET = "<secret>"
```

Without them the build still works; Google Drive upload then needs *Use my own OAuth client* (see below).

Tests (CSV escaping, formatting, atomic write, OAuth and Drive logic against a fake Google; no Playnite or network needed):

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

Releases are built by GitHub Actions ([.github/workflows/release.yml](.github/workflows/release.yml)) when a `vX.Y.Z` tag is pushed.

One-time setup: *Settings > Environments > New environment* `release`, *Deployment branches and tags*: only tags matching `v*`;
add environment secrets `LIBRARY_CSV_GOOGLE_CLIENT_ID` and `LIBRARY_CSV_GOOGLE_CLIENT_SECRET` (the Google "Desktop app" client).
Branches and pull requests never get these secrets.

1. Bump `Version` in `src/LibraryCsvExporter/extension.yaml` and `LibraryCsvExporter.csproj` (keep them equal).
2. In [CHANGELOG.md](CHANGELOG.md), move the `[Unreleased]` entries into a new `[X.Y.Z] - YYYY-MM-DD` section
   and update the compare links at the bottom. Commit and push.
3. Tag and push: `git tag vX.Y.Z` then `git push origin vX.Y.Z`.
4. The workflow checks that the tag matches both versions and the changelog, fails if the secrets are missing, runs the tests,
   builds with the built-in OAuth client, packs `<Id>_<X_Y_Z>.pext` and creates the GitHub release with the changelog section as notes.

Local release build (fallback, e.g. if CI is down): set the two variables (see *Build*), then
`dotnet build src/LibraryCsvExporter/LibraryCsvExporter.csproj -c Release -o dist/build` and
`& "$env:LOCALAPPDATA\Playnite\Toolbox.exe" pack "$PWD\dist\build" "$PWD\dist"`.

## Configure

*Add-ons > Extension settings > Generic > Library CSV Exporter*:

- **Working copy**: every export is first written to the plugin data folder
  (`%APPDATA%\Playnite\ExtensionsData\1371fea5-0bda-415b-b732-1135fe11875c`, or the portable install's `ExtensionsData`).
  *Open folder* shows it. It is then published to the destinations below.
- **Copy to folder** (on by default) with **Output folder**: defaults to `Documents\PlayniteExport`.
  Use *Browse...* to point it at your Google Drive synced folder.
  The file name is always `playnite-library.csv`; the previous export is kept as `playnite-library.previous.csv`.
  Tip: a Drive folder in *mirror* mode (real local files) is the safest target.
- **Upload to Google Drive** (off by default): click *Connect...*, sign in and allow access in the browser.
  The file is uploaded to `My Drive/.playnite/playnite-library.csv` and later exports update the same file
  (it is only uploaded when its content changed). You may move or rename the `.playnite` folder in Drive.
  The plugin can only see files it created itself (Google scope `drive.file`). A failed upload (e.g. offline) is retried on the
  next export and on Playnite start. *Disconnect* revokes access; files in Drive are kept.
- **Export automatically after library update** (on by default; at most once per 5 minutes, a later update is exported at the end of the window).
- **Export on Playnite start if the last export is older than 24 hours** (on by default).

Manual export: *Main menu > Extensions > Library CSV Exporter > Export library to CSV*. A notification shows the result
for each destination.

### Use your own Google OAuth client

Optional, for users who do not want to rely on the client built into the release (or for builds without one).

1. In [Google Cloud Console](https://console.cloud.google.com/), create a project and enable the **Google Drive API**.
2. *Google Auth Platform > Branding / Audience*: user type *External*; add your own Google account as a test user,
   or publish the app (in *Testing* mode Google expires the sign-in after 7 days and you must reconnect).
3. *Data access*: add the scope `https://www.googleapis.com/auth/drive.file` only.
4. *Clients > Create client*: type **Desktop app**. Copy the client ID and secret.
5. Plugin settings: tick *Use my own OAuth client*, paste both values, *Connect...*.

The secret is stored encrypted for your Windows user (DPAPI) in the plugin data folder, never in Playnite's `config.json`.
Changing the client disconnects the account, and the next upload creates a new `.playnite` folder
(the new client cannot see files created by the old one); delete the old folder in Drive if you like.

### Privacy

Full text: [privacy policy](https://mark00s.github.io/playnite-csv-to-gdrive-exporter/privacy).

The plugin sends only `playnite-library.csv` to your own Google Drive, and only when *Upload to Google Drive* is enabled and an
account is connected. It does not read any other Drive content. The sign-in token stays on your computer, encrypted for your Windows user.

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
