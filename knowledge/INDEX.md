# Knowledge index

One line per note. Keep current: update this file in the same change as any note.

- [playnite-sdk.md](playnite-sdk.md) – Which Playnite SDK members the plugin uses, their exact types (Game fields, ReleaseDate, menu, settings, notifications), SDK version and how it was verified.
- [decisions.md](decisions.md) – Dated decision log: CSV vs JSON, SDK version pin, compile-only SDK reference, debounce design, settings shape, test strategy, CHANGELOG as release-notes source.
- [gotchas.md](gotchas.md) – Build/runtime traps hit so far and their fixes: NuGet restore NU1301, SourceLink vs SHA-256 git repo, DLL locked by running Playnite, `new Game()` random GameId, File.Replace on sync drives, SDK version vs Playnite version.

Related docs (not knowledge notes): `docs/csv-schema.md` (column contract), `docs/architecture.md` (data flow), `docs/manual-test.md` (Playnite checks).
