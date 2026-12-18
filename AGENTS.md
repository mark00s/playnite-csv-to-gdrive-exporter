# AGENTS.md

Read this file and `knowledge/INDEX.md` first, every session.

## Purpose

A Playnite Generic plugin (C#, .NET Framework 4.6.2) that exports the whole Playnite library to one CSV file.
The CSV lands in a folder synced to Google Drive, where an external assistant reads it to keep a backlog checklist current.
One row per game copy; the consumer merges rows by title. The plugin is read-only towards Playnite and writes only a local file.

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
docs/        architecture.md, csv-schema.md (column contract), manual-test.md
knowledge/   INDEX.md + curated notes (SDK facts, decisions, gotchas)
src/LibraryCsvExporter/   Plugin.cs (triggers, menu, debounce), Exporter.cs (rows, atomic write),
                          CsvWriter.cs (RFC 4180), Settings.cs, SettingsView.xaml, extension.yaml, icon.png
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
- Never modify game data; never set Completion Status automatically. No network calls.
- An export failure must never crash Playnite: catch at trigger level, log via `LogManager.GetLogger()`.
