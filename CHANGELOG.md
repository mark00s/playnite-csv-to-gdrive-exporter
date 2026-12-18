# Changelog

All notable changes to this project are documented in this file.
The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).
CSV schema changes are also recorded in [docs/csv-schema.md](docs/csv-schema.md).

## [Unreleased]

## [0.2.0] - 2026-12-18

### Added

- Optional upload to Google Drive: *Connect...* signs in through the browser (Google scope `drive.file`, only files the plugin
  creates). The CSV goes to `My Drive/.playnite/playnite-library.csv`; later exports update the same file, and only when its
  content changed. The folder can be moved or renamed in Drive. A failed upload is retried on the next export and on Playnite start.
- *Use my own OAuth client* (advanced): use a Google Cloud "Desktop app" client of your own instead of the built-in one.
- Settings show the working copy folder with an *Open folder* button.

### Changed

- Every export is first written to a working copy in the plugin data folder, then copied to the output folder
  (*Copy to folder*, on by default, same folder as before) and/or uploaded to Google Drive. Existing settings keep working unchanged.
- The startup check ("older than 24 hours") now looks at the working copy.
- The manual export notification reports the result per destination.

### Security

- The Google sign-in token and a custom client secret are stored encrypted for the current Windows user (DPAPI) in the plugin
  data folder, never in Playnite's settings file. Network access happens only when the upload is enabled and an account is connected.

## [0.1.0] - 2026-12-18

First release: a Playnite generic plugin that exports the whole library to `playnite-library.csv`
(one row per owned copy) for a Google Drive synced folder.

### Added

- Export triggers: after library update (at most once per 5 minutes, with a trailing export),
  manual menu item *Extensions > Library CSV Exporter > Export library to CSV*,
  and on startup if the last export is older than 24 hours.
- 20 CSV columns, including Source, Platforms, Playtime, Completion Status, Genres, Tags, Categories and scores.
- RFC 4180 output, UTF-8 with BOM (Polish diacritics display correctly in Excel and Google Sheets),
  CRLF line endings, ISO 8601 dates with UTC offset.
- Atomic write through a temp file; the previous export is kept as `playnite-library.previous.csv`.
- Settings: output folder with a folder picker, toggles for the automatic exports.
- Read-only access to Playnite, no network access.

### Requirements

- A Playnite build that ships `Playnite.SDK.dll` 6.19 or newer.

[Unreleased]: https://github.com/mark00s/playnite-csv-to-gdrive-exporter/compare/v0.2.0...HEAD
[0.2.0]: https://github.com/mark00s/playnite-csv-to-gdrive-exporter/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/mark00s/playnite-csv-to-gdrive-exporter/releases/tag/v0.1.0
