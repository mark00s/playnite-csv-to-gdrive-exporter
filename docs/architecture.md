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
Exporter.WriteAtomically  ──▶  working copy: <plugin data>/playnite-library.csv (+ .previous.csv)   ← always
   │
   ├─[Copy to folder, default on]──▶ Exporter.CopyToFolder: temp file + File.Replace into OutputFolder (+ backup)
   │                                   └─▶ Google Drive for desktop may sync that folder
   │
   └─[Upload to Google Drive, default off, connected]──▶ GoogleDriveUploader
                                       SHA-256 equal to last upload? skip : Drive REST v3 create/update
                                       My Drive/.playnite/playnite-library.csv (same file id across exports)
   ▼
external assistant reads the CSV from Drive
```

`<plugin data>` is `Plugin.GetPluginUserDataPath()` (`ExtensionsData\<plugin id>`). Destinations are independent: a failure in one
is logged and reported and does not stop the other; only a failure of the working copy fails the export.

## Components

- `Plugin.cs` – `LibraryCsvExporterPlugin : GenericPlugin`. Triggers:
  - `OnLibraryUpdated` (if enabled in settings), debounced.
  - Main menu `Extensions > Library CSV Exporter > Export library to CSV` (manual, never debounced, notification per destination).
  - `OnApplicationStarted` (background): if enabled and the working copy is missing or older than 24 h, debounced export;
    otherwise, if the upload is enabled and the working copy differs from the last upload, upload only.
  - After *Connect* in settings: upload only.
  All exports and uploads run on background tasks and are serialized with one lock. Exceptions are caught at trigger level.
  Sets `ServicePointManager.SecurityProtocol |= Tls12` once (Google requires TLS 1.2).
- `Exporter.cs` – row building, formatting, atomic write, `CopyToFolder`.
- `CsvWriter.cs` – hand-written escaping (no CSV library: see decisions).
- `Settings.cs` / `SettingsView.xaml` – working copy (read-only, *Open folder*), *Copy to folder* + output folder,
  Google Drive toggle, Connect / Cancel sign-in / Disconnect, status, custom OAuth client (id + secret in a `PasswordBox`),
  automatic-export toggles. Connect/Disconnect act immediately; Cancel in the dialog does not undo a connect.
- `GoogleDrive/OAuthClient.cs` – installed-app OAuth: PKCE S256 + `state`, system browser via `Process.Start`,
  loopback redirect on `127.0.0.1:<random port>` served by a `TcpListener` (no `HttpListener` URL ACL needed),
  5 minute timeout, token exchange / refresh / revoke.
- `GoogleDrive/DriveClient.cs` – Drive REST v3 over `HttpClient`: find/create folder, find/create (multipart)/update (media) file,
  existence check. 401 → refresh once; 429/5xx/network → up to 3 attempts with backoff; 30 s timeout per request.
- `GoogleDrive/GoogleDriveUploader.cs` – connection state, access-token cache, upload-if-changed, recreate missing folder/file,
  `invalid_grant` → "reconnect needed" (notified once).
- `GoogleDrive/DriveStateStore.cs` – plugin data files: `gdrive-state.json` (client id, e-mail, folder/file ids, last hash/time/error),
  DPAPI-encrypted `gdrive-token.bin` and `gdrive-client-secret.bin`.
- `GoogleDrive/OAuthClientConfig.cs` – built-in client (generated `obj/OAuthConfig.g.cs` from `LIBRARY_CSV_GOOGLE_CLIENT_ID/_SECRET`)
  or the user's own. The stored token belongs to one client id; a different client means "not connected".
- `GoogleDrive/Json.cs` – `DataContractJsonSerializer` DTOs (no Newtonsoft dependency of our own).

## Google Drive security model

- Scope `drive.file`: the plugin sees only the folder and file it created; non-sensitive scope (no Google security assessment).
- The built-in client id/secret are extractable from the DLL by design (installed apps cannot keep secrets). Login security rests on
  PKCE, the loopback redirect and user consent. Extracted values allow consent-screen impersonation and quota abuse, not data access.
- No network call happens unless the upload is enabled and a refresh token exists for the current client.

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
