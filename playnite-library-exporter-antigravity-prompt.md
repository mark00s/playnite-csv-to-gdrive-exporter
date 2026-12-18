# Task: Build a Playnite library exporter plugin (CSV)

You are working in my repository. Build a complete, working Playnite Generic plugin in C# that exports my entire Playnite game library (all sources: Steam, Epic, GOG, etc.) to a CSV file, so an external assistant can read it from a synced folder (Google Drive) and keep my backlog checklist up to date. One backlog entry per title; the same game owned on several platforms gets one row per copy, and the consumer merges rows by title and attaches source labels (e.g. [Steam] [GOG]).

## Repository structure (create exactly this layout)

```
.
├── AGENTS.md                  # agent conventions, read this first every session
├── README.md                  # human-facing: build, install, configure, verify
├── .gitignore                 # bin/, obj/, *.pext, export samples with real data
├── docs/
│   ├── architecture.md        # design decisions, data flow, why CSV
│   ├── csv-schema.md          # column contract, versioning rules
│   └── manual-test.md         # step-by-step manual verification in Playnite
├── knowledge/                 # AI knowledge base, curated notes, not raw dumps
│   ├── INDEX.md               # one line per note: path + what it answers; keep current
│   ├── playnite-sdk.md        # verified SDK API facts used by this plugin, with doc URLs
│   ├── decisions.md           # dated decision log (what, why, alternatives rejected)
│   └── gotchas.md             # build/runtime traps actually hit, with fixes
├── src/
│   └── LibraryCsvExporter/
│       ├── LibraryCsvExporter.csproj
│       ├── extension.yaml
│       ├── icon.png
│       ├── Plugin.cs          # GenericPlugin entry point, triggers, menu
│       ├── Exporter.cs        # library -> rows -> CSV, atomic write
│       ├── CsvWriter.cs       # RFC 4180 escaping, no external dependencies
│       ├── Settings.cs        # settings model + view model
│       └── SettingsView.xaml  # minimal settings UI (or code-built equivalent)
├── tests/
│   └── LibraryCsvExporter.Tests/   # only if testable without Playnite runtime;
│                                   # otherwise document why in knowledge/decisions.md
└── samples/
    └── playnite-library.sample.csv  # 3-5 fictional rows, never my real library
```

Rules for agents working in this repo:

- Read `AGENTS.md` and `knowledge/INDEX.md` first. Do NOT recursively list or read the whole tree to orient yourself; the index tells you which note answers which question.
- When you learn a durable fact (SDK behavior, build trap, design decision), write it into the matching `knowledge/` note and update `knowledge/INDEX.md` in the same change. Keep notes short and factual, with source URLs.
- Never commit my real exported library, credentials, or absolute paths from my machine. Samples use fictional data.
- All code, comments, and documentation in English.

`AGENTS.md` must contain, at minimum: project purpose in 3 lines, build/test commands, the repo map above (short form), the knowledge-base rule above, and the hard constraints from the next section.

## Environment constraints (important)

- Do NOT require Visual Studio. I will build with the standalone .NET SDK CLI (`dotnet build`) and edit in VS Code / Antigravity.
- Playnite plugins target **.NET Framework 4.6.2** (`net462`). Use an SDK-style `.csproj` so `dotnet build` works.
- Add the `Microsoft.NETFramework.ReferenceAssemblies` NuGet package (PrivateAssets=all) so the build does not need a .NET Framework targeting pack / Developer Pack installed.
- Reference the Playnite SDK via the `PlayniteSDK` NuGet package (latest 6.x). Do not reference Playnite's internal assemblies, only the SDK.
- Avoid external dependencies beyond the SDK and the BCL. In particular, do not add Newtonsoft.Json, CsvHelper, or other NuGet packages that Playnite also ships, because Playnite cannot load multiple versions of the same assembly. Write CSV escaping by hand (it is ~30 lines).
- Set `LangVersion` to a version the SDK-style build supports for net462 (e.g. 7.3 or latest with care); avoid language features that need runtime support not present in .NET Framework 4.6.2.

## Functional requirements

1. Generic plugin class inheriting from `GenericPlugin`, with a proper constructor taking `IPlayniteAPI`.
2. Export triggers:
   - Automatically after `OnLibraryUpdated` (library sync finished).
   - Manually via a main-menu entry: "Export library to CSV".
   - Optionally on application start if the last export is older than 24 hours.
3. Export content, one row per game copy from `PlayniteApi.Database.Games`, with exactly these columns in this order (the consumer parses by header name, but keep the order stable):
   `Id,Name,GameId,Source,Platforms,IsInstalled,Added,LastActivity,PlaytimeSeconds,PlayCount,CompletionStatus,ReleaseDate,Genres,Tags,Categories,Hidden,Favorite,UserScore,CommunityScore,CriticScore`
   - `Id`: Playnite GUID. `GameId`: source-specific id (e.g. Steam app id). `Source`: source name resolved from `SourceId` (e.g. "Steam", "Epic", "GOG"; empty if none).
   - `CompletionStatus`: name resolved from `CompletionStatusId` (e.g. "Completed", "Beaten", "Playing", "Not Played"). This is how I may mark finished games; export it faithfully, empty if unset. Do not invent a status from playtime or categories.
   - Multi-value fields (`Platforms`, `Genres`, `Tags`, `Categories`): names joined with `;` inside the single CSV field.
   - Booleans as `true`/`false`. Numbers invariant-culture (dot decimal separator). Empty field for null/unknown, never the string "null".
   - Resolve all ID references to names via the corresponding database collections. Handle nulls safely; a single bad record must not fail the whole export.
4. CSV format: RFC 4180. Header row exactly as above. Quote fields containing comma, quote, or newline; double internal quotes. UTF-8 **with BOM** so Excel and Google Sheets open Polish diacritics correctly. CRLF line endings. Dates ISO 8601 with offset (e.g. `2026-12-18T18:00:00+01:00`); `ReleaseDate` may be date-only if that is all Playnite knows.
   Document this contract in `docs/csv-schema.md`, including: schema version is the header set; adding columns at the end is backward compatible, renaming/removing is not.
5. Output path: configurable in plugin settings (Playnite plugin settings UI with a folder picker), defaulting to a `PlayniteExport` folder inside the user's Documents. The file name is fixed: `playnite-library.csv`. I will point it at my Google Drive synced folder myself.
6. Write atomically: write to a temp file in the same folder, then replace the target, so a reader never sees a half-written file. Keep one backup copy `playnite-library.previous.csv`.
7. Logging via Playnite's `LogManager.GetLogger()`: log export start, game count, path, and any exception. Never crash Playnite because of an export failure; catch exceptions at the trigger level and show a Playnite notification only on manual export failure/success.
8. Debounce: if `OnLibraryUpdated` fires repeatedly, do not export more often than once per 5 minutes unless triggered manually.

## Deliverables

- The repository layout above, fully populated: `AGENTS.md`, `README.md`, `docs/`, `knowledge/` with INDEX and the three notes seeded with the facts from this brief, `samples/playnite-library.sample.csv`.
- SDK-style `.csproj` targeting `net462`, referencing `PlayniteSDK` and `Microsoft.NETFramework.ReferenceAssemblies` (PrivateAssets=all), with `extension.yaml` and icon copied to output.
- `extension.yaml` manifest: Id, Name ("Library CSV Exporter"), Author, Version, Module (DLL name), Type: GenericPlugin.
- Plugin source code, settings class + settings view (keep it minimal: output folder + "export on library update" toggle).
- `README.md` (English) with:
  - Prerequisites: .NET SDK only (no Visual Studio), Playnite installed.
  - Build: `dotnet build -c Release`.
  - Install for development: Playnite Settings -> For developers -> add the build output folder as external extension, restart Playnite.
  - Package a `.pext`: use `Toolbox.exe pack <built-extension-folder> <target-folder>` from the Playnite install directory.
  - How to configure the output folder, set Completion Status on games, and verify the CSV (open in Sheets/Excel, check diacritics and row count).

## Verification you must do

- Run `dotnet build -c Release` and fix all errors/warnings you introduced. Report the exact command output summary.
- Unit-test or otherwise verify CSV escaping with titles containing commas, quotes, newlines, and Polish diacritics; show the sample output.
- If you cannot run Playnite itself, say so explicitly and point to `docs/manual-test.md` instead of claiming it works.
- Double-check the Playnite SDK API surface you use against the actual `PlayniteSDK` 6.x package / official docs at https://api.playnite.link/ (GenericPlugin, OnLibraryUpdated, IPlayniteAPI.Database, Game model fields, CompletionStatus). Do not invent API members; if a field name differs, adapt and record it in `knowledge/playnite-sdk.md`.

## Out of scope

- No network calls, no uploading anywhere; the plugin only writes a local file.
- No modifying game data in Playnite; read-only access to the database. In particular, never set Completion Status automatically.
- No publishing to the Playnite add-on database.
