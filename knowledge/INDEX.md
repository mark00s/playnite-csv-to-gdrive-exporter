# Knowledge index

One line per note. Keep current: update this file in the same change as any note.

- [playnite-sdk.md](playnite-sdk.md) – Which Playnite SDK members the plugin uses, their exact types (Game fields, ReleaseDate, menu, settings, notifications), SDK version and how it was verified.
- [decisions.md](decisions.md) – Dated decision log: CSV vs JSON, SDK version pin, compile-only SDK reference, debounce design, settings shape, test strategy, CHANGELOG as release-notes source, v0.2 Google Drive upload (working copy + destinations, drive.file, built-in vs custom OAuth client), releases from GitHub Actions with environment secrets (age rejected), public pages on GitHub Pages, actions pinned by SHA.
- [google-drive.md](google-drive.md) – Google OAuth (installed app, loopback, PKCE) and Drive v3 facts the uploader relies on, which were verified by unit tests vs. still to verify against real Google, JSON choice, build-time client injection, `redirect_uri_mismatch` cause.
- [gotchas.md](gotchas.md) – Build/runtime traps hit so far and their fixes: NuGet restore NU1301, SourceLink vs SHA-256 git repo, DLL locked by running Playnite, `new Game()` random GameId, File.Replace on sync drives, SDK version vs Playnite version, release CI on a SHA-256 repo and `.pext` packing without Playnite.

Related docs (not knowledge notes): `docs/csv-schema.md` (column contract), `docs/architecture.md` (data flow), `docs/manual-test.md` (Playnite checks), `docs/plans/v0.2-google-drive.md` (Google Drive upload plan and reasoning, implemented).
