# CSV schema (contract)

File: `playnite-library.csv` in the configured output folder. Backup of the previous export: `playnite-library.previous.csv`.

## Format

- RFC 4180. First line is the header. Separator `,`. Record terminator CRLF (`\r\n`).
- Fields containing `,`, `"`, CR or LF are wrapped in `"`; inner `"` is doubled. Other fields are not quoted.
  A quoted field may contain a raw line break (e.g. a title with a newline): use a real CSV parser, not `split("\n")`.
- Encoding: UTF-8 **with BOM** (`EF BB BF`), so Excel and Google Sheets show Polish diacritics correctly.
- Null / unknown values: empty field. The literal string `null` never appears.
- Booleans: `true` / `false`. Numbers: invariant culture, no thousands separator.
- One row per game copy (Playnite database entry). The same title owned on Steam and GOG appears twice, with different `Id`, `GameId`, and `Source`.

## Columns (in this order)

| # | Column | Type | Description |
|---|--------|------|-------------|
| 1 | `Id` | GUID | Playnite database id. Stable for the life of the entry. |
| 2 | `Name` | text | Game title as shown in Playnite. |
| 3 | `GameId` | text | Source-specific id (e.g. Steam app id). For manually added games Playnite generates a GUID. |
| 4 | `Source` | text | Source name resolved from `SourceId` (`Steam`, `Epic`, `GOG`, ...). Empty if none. |
| 5 | `Platforms` | list | Platform names, joined with `;`. |
| 6 | `IsInstalled` | bool | |
| 7 | `Added` | datetime | Date added to library. |
| 8 | `LastActivity` | datetime | Last played. Empty if never played. |
| 9 | `PlaytimeSeconds` | integer | Total playtime in seconds (`0` if never played). |
| 10 | `PlayCount` | integer | Number of sessions. |
| 11 | `CompletionStatus` | text | Name resolved from `CompletionStatusId`, exactly as configured in Playnite (e.g. `Completed`, `Beaten`, `Playing`, `Not Played`). Empty if unset or unknown. Never derived from playtime or categories. |
| 12 | `ReleaseDate` | date | `yyyy-MM-dd`, or reduced precision `yyyy-MM` / `yyyy` when Playnite knows only that much. |
| 13 | `Genres` | list | Names joined with `;`. |
| 14 | `Tags` | list | Names joined with `;`. |
| 15 | `Categories` | list | Names joined with `;`. |
| 16 | `Hidden` | bool | |
| 17 | `Favorite` | bool | |
| 18 | `UserScore` | integer 0-100 | Empty if unset. |
| 19 | `CommunityScore` | integer 0-100 | Empty if unset. |
| 20 | `CriticScore` | integer 0-100 | Empty if unset. |

Datetimes are ISO 8601 with the local UTC offset at that instant, e.g. `2026-12-18T18:00:00+01:00`
(summer dates carry `+02:00` in Poland). Seconds precision.

List fields: unknown ids are dropped, duplicates removed, order kept as stored in Playnite.
A `;` inside a single name is **not** escaped; such names are ambiguous after splitting (rare in practice).

## Versioning

- The schema version **is the header set**. There is no separate version column.
- Adding new columns **at the end** is backward compatible. Consumers must parse by header name and ignore unknown columns.
- Renaming, removing, or reordering columns, or changing a column's format, is a **breaking change**: avoid it;
  if unavoidable, document it here with a date and tell the consumer.

## Change log

- 2026-12-18: initial schema, 20 columns as above.
