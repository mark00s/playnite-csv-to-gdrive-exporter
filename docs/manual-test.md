# Manual test in Playnite

Unit tests cover CSV escaping, formatting, the atomic write and copy, and the OAuth/Drive logic against a fake Google.
Everything that needs the Playnite runtime or the real Google is verified here, by hand.

## Setup

1. `dotnet build -c Release` in the repo root.
2. Playnite: *Main menu > Settings > For developers* (in older versions *Add-ons > Settings > For developers*),
   add `<repo>\src\LibraryCsvExporter\bin\Release` to *External extensions*. Restart Playnite.
3. *Add-ons > Installed > Generic* should list **Library CSV Exporter** without a load error.
   If it fails to load, check `%LOCALAPPDATA%\Playnite\extensions.log` (or `playnite.log` for portable installs).

## Checks

| # | Step | Expected |
|---|------|----------|
| 1 | Open the plugin settings (*Add-ons > Extension settings > Generic > Library CSV Exporter*). | Working copy path shown; *Copy to folder* on, output folder defaults to `Documents\PlayniteExport`; *Upload to Google Drive* off; both automatic-export toggles on. |
| 2 | Click *Browse...*, pick a test folder, Save. Reopen settings. | The chosen folder is kept. |
| 3 | Open settings, change the folder, click *Cancel*. Reopen. | Old value is kept. |
| 4 | *Main menu > Extensions > Library CSV Exporter > Export library to CSV*. | Info notification with game count and `Folder: OK (path)`. `playnite-library.csv` exists in the output folder and in the working copy (*Open folder*). |
| 5 | Run the manual export again. | `playnite-library.previous.csv` appears. No `*.tmp` files are left behind. |
| 6 | Open the CSV in Google Sheets (*File > Import*) and in Excel (double-click). | Polish diacritics display correctly; header has 20 columns; row count = games in Playnite (*All* filter including hidden). |
| 7 | Set *Completion Status* of a game (right-click > *Set Completion Status*), export manually. | `CompletionStatus` column shows that status name for that game. |
| 8 | Find a game owned on two sources. | Two rows with the same `Name`, different `Source`. |
| 9 | *Update game library* from the main menu. | After the update finishes, the CSV timestamp changes (check log: "triggered by library update"). |
| 10 | Update the library again within 5 minutes. | Log says "debounced ... scheduled in N s"; one export happens after the window. |
| 11 | Disable *Export automatically after library update*, update the library. | No automatic export. |
| 12 | Set the output folder to a path that cannot be created (e.g. `Z:\nope` with no Z: drive), export manually. | Error notification with `Folder: failed`; working copy still updated; Playnite keeps running; error in the log. |
| 13 | Point the folder to the Google Drive synced folder, export manually. | File appears in Drive on the web; check that `previous` backup is also present (see gotchas for virtual-drive behavior). |
| 14 | Set the working copy timestamp older than 24 h (or delete it), restart Playnite. | CSV is re-exported at startup. |
| 15 | Upgrade from v0.1 (settings saved by 0.1.0), open settings. | Output folder kept, *Copy to folder* on, upload off. |

## Google Drive checks

Build with the `LIBRARY_CSV_GOOGLE_CLIENT_*` variables (or use a custom client, step 30).

| # | Step | Expected |
|---|------|----------|
| 20 | Enable *Upload to Google Drive*, click *Connect...*. | Browser opens Google's consent page listing only "see, edit, create and delete only the specific Google Drive files you use with this app". |
| 21 | Allow access. | Browser shows "Signed in"; settings status "Connected as <e-mail>". An upload runs right away. |
| 22 | Check Drive on the web. | `My Drive/.playnite/playnite-library.csv` exists and opens as CSV (not converted to a Sheet). |
| 23 | Export manually twice without library changes. | First: `Google Drive: uploaded` (or `unchanged`); second: `unchanged, not uploaded`. |
| 24 | Change a game (e.g. completion status), export. | Same Drive file (same link / id) has the new content; Drive shows a new version. |
| 25 | Move and rename `.playnite` in Drive, change a game, export. | The moved file is updated; no new folder appears. |
| 26 | Delete `.playnite` in Drive (and empty trash), export. | A new `.playnite` folder with the file is created. |
| 27 | Disconnect the network, change a game, export. Reconnect, restart Playnite. | Export: `Google Drive: failed ..., will retry`, local copy OK. After restart the log shows "previous upload did not finish" and the upload succeeds. |
| 28 | Revoke access at https://myaccount.google.com/permissions, change a game, export. | One error notification "access was revoked or expired"; status "Reconnect needed"; later exports do not notify again. |
| 29 | Click *Disconnect*. | Status "Not connected"; files stay in Drive; no further network calls (log). |
| 30 | *Use my own OAuth client* with a Desktop client from your own Cloud project, Save, *Connect...*. | Consent page shows your project's app name; upload creates a new `.playnite` folder. |
| 31 | With an account connected, untick *Use my own OAuth client*, Save. | Message that the account was disconnected; status "Not connected". |
| 32 | Click *Connect...*, then *Cancel sign-in* (or wait 5 minutes). | Status "Sign-in cancelled or timed out"; Playnite responsive. |
| 33 | Check `config.json` in the plugin data folder. | No token or secret in it; `gdrive-token.bin` is not readable text. |

## Log lines to look for

`Library CSV export started`, `Library CSV export finished: N games, M skipped, file: ...`, `Library CSV export copied to ...`,
`Google Drive upload: Uploaded|Unchanged`, `Google Drive upload triggered by ...`, and on errors
`Library CSV export (manual|automatic) failed`, `copy to folder ... failed`, `Google Drive upload failed`.
