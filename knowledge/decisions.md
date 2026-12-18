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

## 2026-12-18 – v0.2 Google Drive upload (approved, implemented)

- What: every export writes a working copy to `GetPluginUserDataPath()`, then publishes it to enabled destinations:
  local folder (default on, v0.1 behavior) and Google Drive (default off) at `My Drive/.playnite/playnite-library.csv`.
  OAuth installed-app flow (system browser, loopback redirect, PKCE), scope `drive.file`, Drive REST v3 over `HttpClient`.
  Refresh token encrypted with DPAPI in plugin data, not in `config.json`. Plan: `docs/plans/v0.2-google-drive.md`.
- Why: users without Google Drive for desktop can still feed the consumer. A fixed working copy keeps the startup staleness
  check and upload retry independent of which destinations are on. `drive.file` is a non-sensitive scope (no security audit).
- Rejected: full `drive` scope to pick any existing folder (restricted scope, needs a paid security assessment to publish);
  Google Picker (JavaScript page, too complex for a desktop plugin); `Google.Apis.Drive.v3` (depends on Newtonsoft.Json,
  which Playnite already ships); Playnite's embedded web view for sign-in (Google blocks embedded browsers);
  Drive-only mode without any local file (user wants the local copy kept).
- Built-in OAuth client: id/secret injected at build time from env vars, not committed. They are extractable from the DLL by design
  (Google: installed apps cannot keep secrets); security rests on PKCE, loopback redirect and user consent. Extracted values allow
  consent-screen impersonation and quota abuse, not access to user data. Mitigations: secret rotation, quota monitoring, and an advanced
  "Use my own OAuth client" setting (custom secret DPAPI-encrypted; switching client disconnects and creates a new `.playnite` folder).
  Rejected: token-exchange proxy server (hosted backend out of proportion).
- Replaced the hard constraint "No network calls" in `AGENTS.md` with "network only to Google OAuth/Drive, only when enabled and connected".

## 2026-12-18 – Releases from GitHub Actions, OAuth client in environment secrets

- What: `.github/workflows/release.yml` on `v*.*.*` tags; secrets `LIBRARY_CSV_GOOGLE_CLIENT_ID/_SECRET` in the `release`
  environment restricted to `v*` tags; the job fails if they are missing; `.pext` packed without Playnite Toolbox.
- Why: the built-in client must never be committed, and a release without it would silently lack Drive sign-in.
- Rejected: age-encrypted values committed to the repo (the age key would still have to be a CI secret; ciphertext stays in public
  git history forever, so a later key leak exposes every version; rotation needs commits). Worth revisiting only with many secrets.

## 2026-12-18 – Public pages on GitHub Pages

- What: static `site/` (home, privacy, terms) deployed by `.github/workflows/pages.yml` to
  `https://mark00s.github.io/playnite-csv-to-gdrive-exporter/`.
- Why: Google requires home page and privacy policy links, on one domain, for External apps in production
  (https://support.google.com/cloud/answer/15549049). No own domain needed if `mark00s.github.io` is accepted as the authorized domain.
- Any change to stored or transmitted data must update `site/privacy.html` in the same change.

## 2026-12-19 – GitHub Actions pinned by commit SHA

- What: every `uses:` in `.github/workflows/` points at a full commit SHA, with the release version in a comment (`# vX.Y.Z`).
- Why: a tag can be moved to other code; the release job handles the OAuth client secret and can write releases.
- When bumping: take the SHA of the release tag from the action's own repo and update the comment too. Pins do not update themselves.
