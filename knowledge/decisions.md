# Decision log

## 2026-12-18 – CSV, hand-written, UTF-8 with BOM

- What: export a single RFC 4180 CSV, escaping implemented in `CsvWriter.cs`.
- Why: consumer reads it from Google Drive; opens in Sheets/Excel; Playnite cannot load a second version of assemblies it ships, so no CsvHelper/Newtonsoft.
- Rejected: JSON (not viewable in Sheets), XLSX (needs a library).

## 2026-12-18 – PlayniteSDK pinned to 6.19.0, compile-only

- What: `PackageReference PlayniteSDK 6.19.0` with `ExcludeAssets=runtime`; `Playnite.SDK.dll` is not copied to the output.
- Why: the installed Playnite ships SDK 6.19.0. NuGet has 6.20.0, but Playnite refuses to load plugins built against a newer SDK
  than its own. Playnite provides `Playnite.SDK.dll` at runtime, so shipping a copy is pointless.
- Revisit: bump only after the target Playnite ships the newer SDK (check `Playnite.SDK.dll` file version in the install folder).
- Rejected: "latest 6.x" (6.20.0) as the brief suggested, because it would not load in the Playnite actually installed.

## 2026-12-18 – Resolve names via database collections, not `Game.Source` etc.

- Why: brief requires it; also makes `Exporter` testable without the Playnite runtime (`NameLookup` is filled from plain dictionaries in tests).

## 2026-12-18 – Debounce with trailing export

- What: automatic exports at most once per 5 minutes; a request inside the window schedules one export at the end of it.
- Why: dropping the request would leave the CSV stale after a burst of library updates.
- Startup check uses the CSV file timestamp, no extra persisted state.

## 2026-12-18 – Settings: folder + two toggles

- What: `OutputFolder` (folder picker), `ExportOnLibraryUpdate`, `ExportOnStartupIfStale` (brief lists the startup export as optional, so it is toggleable). Empty folder = default `Documents\PlayniteExport`.

## 2026-12-18 – Tests: xunit on net462, no Playnite runtime

- What: `tests/LibraryCsvExporter.Tests` references the plugin and the SDK (with runtime assets) and constructs `Game` objects directly.
- Covers: escaping (commas, quotes, CR/LF, Polish diacritics), row building, nulls, date formats, BOM/CRLF, backup, skipped bad record.
- Not covered (manual only, see `docs/manual-test.md`): plugin loading, triggers, settings UI, notifications.

## 2026-12-18 – CHANGELOG.md is the source of release notes

- What: `CHANGELOG.md` in Keep a Changelog 1.1.0 format, SemVer tags `vX.Y.Z`; the GitHub release body is the changelog section.
- Why: release notes live in the repo, are reviewed with the code, and stay readable without GitHub.
- Note: `v0.1.0` was tagged before the changelog existed, so the changelog first appears in the commit after the tag.

## 2026-12-18 – Repo-local nuget.config

- What: `nuget.config` clears package sources and fallback folders, uses only nuget.org.
- Why: makes `dotnet build` independent of machine-wide NuGet config (see gotchas: NU1301).
