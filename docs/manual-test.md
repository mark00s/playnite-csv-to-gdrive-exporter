# Manual test in Playnite

Unit tests cover CSV escaping, formatting, and the atomic write. Everything that needs the Playnite runtime is verified here, by hand.

## Setup

1. `dotnet build -c Release` in the repo root.
2. Playnite: *Main menu > Settings > For developers* (in older versions *Add-ons > Settings > For developers*),
   add `<repo>\src\LibraryCsvExporter\bin\Release` to *External extensions*. Restart Playnite.
3. *Add-ons > Installed > Generic* should list **Library CSV Exporter** without a load error.
   If it fails to load, check `%LOCALAPPDATA%\Playnite\extensions.log` (or `playnite.log` for portable installs).

## Checks

| # | Step | Expected |
|---|------|----------|
| 1 | Open the plugin settings (*Add-ons > Extension settings > Generic > Library CSV Exporter*). | Output folder defaults to `Documents\PlayniteExport`; both toggles on. |
| 2 | Click *Browse...*, pick a test folder, Save. Reopen settings. | The chosen folder is kept. |
| 3 | Open settings, change the folder, click *Cancel*. Reopen. | Old value is kept. |
| 4 | *Main menu > Extensions > Library CSV Exporter > Export library to CSV*. | Info notification with game count and path. `playnite-library.csv` exists. |
| 5 | Run the manual export again. | `playnite-library.previous.csv` appears. No `*.tmp` files are left behind. |
| 6 | Open the CSV in Google Sheets (*File > Import*) and in Excel (double-click). | Polish diacritics display correctly; header has 20 columns; row count = games in Playnite (*All* filter including hidden). |
| 7 | Set *Completion Status* of a game (right-click > *Set Completion Status*), export manually. | `CompletionStatus` column shows that status name for that game. |
| 8 | Find a game owned on two sources. | Two rows with the same `Name`, different `Source`. |
| 9 | *Update game library* from the main menu. | After the update finishes, the CSV timestamp changes (check log: "triggered by library update"). |
| 10 | Update the library again within 5 minutes. | Log says "debounced ... scheduled in N s"; one export happens after the window. |
| 11 | Disable *Export automatically after library update*, update the library. | No automatic export. |
| 12 | Set the output folder to a path that cannot be created (e.g. `Z:\nope` with no Z: drive), export manually. | Error notification; Playnite keeps running; error in the log. |
| 13 | Point the folder to the Google Drive synced folder, export manually. | File appears in Drive on the web; check that `previous` backup is also present (see gotchas for virtual-drive behavior). |
| 14 | Set the file timestamp older than 24 h (or delete the CSV), restart Playnite. | CSV is re-exported at startup. |

## Log lines to look for

`Library CSV export started`, `Library CSV export finished: N games, M skipped, file: ...`, and on errors `Library CSV export (manual|automatic) failed`.
