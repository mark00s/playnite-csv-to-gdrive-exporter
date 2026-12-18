# Changelog

All notable changes to this project are documented in this file.
The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).
CSV schema changes are also recorded in [docs/csv-schema.md](docs/csv-schema.md).

## [Unreleased]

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

[Unreleased]: https://github.com/mark00s/playnite-csv-to-gdrive-exporter/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/mark00s/playnite-csv-to-gdrive-exporter/releases/tag/v0.1.0
