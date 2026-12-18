# Architecture

## Data flow

```
Playnite database (read-only)
   │  IPlayniteAPI.Database: Games + Sources, Platforms, Genres, Tags, Categories, CompletionStatuses
   ▼
NameLookup  (id -> name dictionaries, built once per export)
   ▼
Exporter.BuildRow  (one Game -> 20 string fields; a failing record is logged and skipped)
   ▼
CsvWriter  (RFC 4180 escaping, CRLF)
   ▼
Exporter.WriteAtomically
   temp file in target folder  ──File.Replace──▶  playnite-library.csv
                                                  playnite-library.previous.csv (backup)
   ▼
Google Drive for desktop syncs the folder  ──▶  external assistant reads the CSV
```

## Components

- `Plugin.cs` – `LibraryCsvExporterPlugin : GenericPlugin`. Triggers:
  - `OnLibraryUpdated` (if enabled in settings), debounced.
  - Main menu `Extensions > Library CSV Exporter > Export library to CSV` (manual, never debounced, shows a notification).
  - `OnApplicationStarted`: if enabled and the CSV is missing or older than 24 h (file timestamp), debounced like the library trigger.
  All exports run on a background task and are serialized with a lock. Exceptions are caught at trigger level.
- `Exporter.cs` – row building, formatting, atomic write.
- `CsvWriter.cs` – hand-written escaping (no CSV library: see decisions).
- `Settings.cs` / `SettingsView.xaml` – output folder (with folder picker), two toggles.

## Debounce

Automatic exports run at most once per 5 minutes. A request inside the window is not dropped: one trailing export is
scheduled at the end of the window, so the file always ends up reflecting the latest library state.
Manual exports ignore the window.

## Why CSV

- The consumer is an assistant reading a file from Google Drive; CSV is readable by it, by Google Sheets, and by Excel without tooling.
- Flat rows match the use case (one line per owned copy, merged by title downstream).
- No serializer dependency: Playnite already ships Newtonsoft.Json and loading a second version is impossible; CSV escaping is ~30 lines.
- JSON was rejected because it does not open in Sheets for a quick human check, and its only advantage (nested lists) is covered by `;`-joined fields.

## Why atomic write

Google Drive for desktop may upload the file while it is being written. Writing to a temp file in the same folder and swapping it in
means the synced file is always complete. The temp file name ends with `.tmp` and is removed on any failure.
