# Google OAuth and Drive facts

Written 2026-12-18 while implementing v0.2. "Unit-tested" means checked against `tests/.../GoogleDrive/FakeGoogle.cs`, not real Google.

## OAuth for installed apps

- Doc: https://developers.google.com/identity/protocols/oauth2/native-app
- Endpoints: auth `https://accounts.google.com/o/oauth2/v2/auth`, token `https://oauth2.googleapis.com/token`,
  revoke `https://oauth2.googleapis.com/revoke` (form field `token`).
- Loopback redirect `http://127.0.0.1:<port>/` with any free port; PKCE `code_challenge_method=S256`.
  RFC 7636 example verifier/challenge pair is used as a unit test.
- `access_type=offline` + `prompt=consent` so a refresh token is returned on every connect.
- "Desktop app" clients still send `client_secret` on token requests; Google says installed apps cannot keep it secret.
- Embedded browsers (e.g. Playnite's CefSharp web view) are blocked by Google for sign-in: use the system browser.
- External app in *Testing* publishing status: refresh tokens expire after 7 days (expect `invalid_grant`).
- `invalid_grant` on refresh = revoked/expired token → plugin marks "reconnect needed".
- Loopback listener is a `TcpListener` on `IPAddress.Loopback`, port 0: `HttpListener` prefixes may need a URL ACL (admin)
  on Windows. Browsers can open speculative connections that send nothing; each read has a 5 s timeout. Unit-tested end to end
  with a real local HTTP request (favicon + callback, forged `state` ignored, `error=access_denied`).

- `Error 400: redirect_uri_mismatch` on the consent page (hit 2026-12-18): check the client type first. The random loopback port
  needs a "Desktop app" client; a "Web application" client needs exact redirect URIs. The type cannot be changed: create a new client.
  In the downloaded JSON, Desktop has the top-level key `installed`, Web has `web`.

## Drive v3

- Doc: https://developers.google.com/drive/api/reference/rest/v3/files ; scopes: https://developers.google.com/drive/api/guides/api-specific-auth
- `drive.file` is non-sensitive; the app sees only files it created or the user opened with it. A folder the app created stays
  accessible after the user moves or renames it. Files created by one OAuth client are not visible to another client.
- Create folder: `POST /drive/v3/files` with `mimeType=application/vnd.google-apps.folder` (no `parents` = My Drive root).
- Create file with content: `POST /upload/drive/v3/files?uploadType=multipart` (`multipart/related`: JSON metadata, then media);
  for files up to 5 MB. Update content: `PATCH /upload/drive/v3/files/{id}?uploadType=media`. Id stays the same; Drive keeps revisions.
- Search: `GET /drive/v3/files?q=...` with `name = '...'`, `'<id>' in parents`, `trashed = false`; quotes escaped as `\'`.
- Uploading with `mimeType=text/csv` and no conversion keeps a CSV file (not a Google Sheet).

### Still to verify against real Google (manual test steps 20-33)

- `about?fields=user(emailAddress)` works with only `drive.file` (failure is only logged; the e-mail label is cosmetic).
- Whether publishing the consent screen "In production" with only `drive.file` requires brand verification.

## Implementation choices

- JSON: `DataContractJsonSerializer` (framework). `Playnite.SDK.Data.Serialization` exists in SDK 6.19 but wraps an
  `IDataSerializer` that Playnite provides at runtime (SDK XML docs), so tests would depend on the Playnite runtime.
- HTTP: `System.Net.Http.HttpClient` from the framework (`<Reference Include="System.Net.Http" />`), handler injected in tests.
- Built-in client: MSBuild target `GenerateOAuthConfig` writes `src/LibraryCsvExporter/obj/OAuthConfig.g.cs` from
  `LIBRARY_CSV_GOOGLE_CLIENT_ID/_SECRET` before compile (also before WPF markup compile). Constants are inlined as UTF-16 in the DLL,
  so search for them with a UTF-16 pattern when checking a build.
