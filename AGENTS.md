# AGENTS.md

Read this file and `knowledge/INDEX.md` first, every session.

## Purpose

A Playnite Generic plugin (C#, .NET Framework 4.6.2) that exports the whole Playnite library to one CSV file.
The CSV is written to a working copy in the plugin data folder, then copied to a local folder (e.g. synced by Google Drive for desktop)
and/or uploaded to `My Drive/.playnite/` via the Drive API (optional, OAuth sign-in). An external assistant reads it to keep a backlog
checklist current. One row per game copy; the consumer merges rows by title. The plugin is read-only towards Playnite.

## Commands

```powershell
dotnet build -c Release                 # builds plugin + tests (solution in repo root)
dotnet test -c Release                  # runs unit tests on net462
```

Plugin output (load this folder in Playnite as an external extension): `src/LibraryCsvExporter/bin/Release/`.
Regenerate the sample CSV: set `LIBRARY_CSV_SAMPLE_OUT` to `samples/playnite-library.sample.csv` (absolute path), then run `dotnet test`.

## Repo map

```
AGENTS.md, README.md (incl. release steps), CHANGELOG.md, nuget.config, Directory.Build.props, LibraryCsvExporter.sln
.github/workflows/release.yml   tag vX.Y.Z -> test, build with OAuth secrets, pack .pext, GitHub release
.github/workflows/pages.yml     main -> publish site/ to GitHub Pages
site/        public home page, privacy policy, terms (linked from the Google consent screen; keep in step with data handling)
docs/        architecture.md, csv-schema.md (column contract), manual-test.md, plans/ (proposed designs)
knowledge/   INDEX.md + curated notes (SDK facts, decisions, gotchas)
src/LibraryCsvExporter/   Plugin.cs (triggers, menu, debounce, destinations), Exporter.cs (rows, atomic write, copy),
                          CsvWriter.cs (RFC 4180), Settings.cs, SettingsView.xaml, extension.yaml, icon.png
                          GoogleDrive/ (OAuth loopback+PKCE, Drive REST client, uploader, DPAPI state store, JSON DTOs)
tests/LibraryCsvExporter.Tests/   xunit, net462, no Playnite runtime needed
samples/     playnite-library.sample.csv (fictional data only)
```

## Knowledge-base rule

- Do NOT recursively list or read the whole tree to orient yourself; `knowledge/INDEX.md` says which note answers which question.
- When you learn a durable fact (SDK behavior, build trap, design decision), write it into the matching `knowledge/` note
  and update `knowledge/INDEX.md` in the same change. Keep notes short and factual, with source URLs.
- Never commit a real exported library, credentials, or absolute paths from anyone's machine. Samples use fictional data.
- All code, comments, and documentation in English.
- Every user-visible change gets a line under `[Unreleased]` in `CHANGELOG.md` (Keep a Changelog format) in the same change.
  GitHub release notes are copied from the matching changelog section, never written separately.

## Hard constraints

- No Visual Studio required: SDK-style `.csproj`, build with `dotnet build`.
- Target `net462`; `LangVersion` 7.3. No language/runtime features beyond .NET Framework 4.6.2.
- `Microsoft.NETFramework.ReferenceAssemblies` with `PrivateAssets=all` (no targeting pack needed).
- Reference only the `PlayniteSDK` NuGet package (compile-only, `ExcludeAssets=runtime`), never Playnite internals.
  Do not bump its version past the SDK shipped by the Playnite version you target (see `knowledge/decisions.md`).
- No extra runtime dependencies (no Newtonsoft.Json, CsvHelper, ...): Playnite cannot load two versions of one assembly.
- CSV contract in `docs/csv-schema.md` is an API: only append columns at the end; never rename, reorder, or remove.
- Never modify game data; never set Completion Status automatically.
- Network only to Google OAuth and Drive endpoints, only when the user enabled the upload and connected an account;
  never read Drive content the plugin did not create. Scope stays `drive.file`.
- Secrets (refresh token, custom client secret) only DPAPI-encrypted in plugin data, never in `config.json` or the repo.
  The built-in OAuth client comes from `LIBRARY_CSV_GOOGLE_CLIENT_ID` / `_SECRET` at build time; never commit the values.
- An export failure must never crash Playnite: catch at trigger level, log via `LogManager.GetLogger()`.
