# Gotchas

## NU1301 "local source ... does not exist" on restore

- Symptom: `dotnet build` fails at restore with NU1301 pointing at `...\Godot\mono\GodotNuGetFallbackFolder`.
- Cause: a user-level config (`%APPDATA%\NuGet\config\*.config`) adds a `fallbackPackageFolders` entry that no longer exists.
  `<clear/>` under `packageSources` alone does not help.
- Fix: repo `nuget.config` clears both `fallbackPackageFolders` and `packageSources`.
  Diagnose with `dotnet nuget config paths`.
- Ref: https://learn.microsoft.com/nuget/reference/nuget-config-file

## SourceLink fails in a SHA-256 git repo

- Symptom: `error : SourceRoot.RevisionId ... is not a valid commit hash: "<64 hex chars>"` from `Microsoft.SourceLink.GitHub.targets`.
  Appears only once the repo has a commit (an empty repo builds fine).
- Cause: this repo uses `extensions.objectformat=sha256`; SourceLink (enabled by default in the .NET 8+ SDK) accepts only SHA-1 hashes.
- Fix: `Directory.Build.props` sets `EnableSourceLink=false`.

## Running Playnite locks `bin\Release\LibraryCsvExporter.dll`

- Symptom: MSB3027 "file is locked by: Playnite Desktop Application" when `bin\Release` is registered as an external extension.
- Fix: close Playnite before `dotnet build`, or build elsewhere: `dotnet build src/LibraryCsvExporter/LibraryCsvExporter.csproj -c Release -o dist/build`
  and for tests `dotnet test tests/LibraryCsvExporter.Tests/LibraryCsvExporter.Tests.csproj -c Release -p:OutputPath=<abs path>\dist\testbin\`.
  Never pack a `.pext` from a folder whose build just failed: it may contain a stale DLL.

## No .NET SDK, only runtimes

- `dotnet --info` shows "No SDKs were found" when only runtimes are installed. Install with `winget install Microsoft.DotNet.SDK.10`.
  The .NET 10 SDK builds `net462` WPF projects fine with `Microsoft.NETFramework.ReferenceAssemblies`.

## `new Game()` sets a random `GameId`

- The SDK constructor fills `GameId` with a new GUID string. Tests/samples must set `GameId` explicitly to stay deterministic.

## SDK newer than installed Playnite

- A plugin built against a newer `PlayniteSDK` than the Playnite install's `Playnite.SDK.dll` will not load. Check the DLL file version
  in the Playnite folder before bumping the package (see decisions).

## Atomic replace on synced / virtual drives (not yet verified)

- `File.Replace` (Win32 `ReplaceFile`) can fail on non-NTFS or virtual file systems (e.g. Google Drive for desktop streaming drive `G:`).
  The exporter falls back to copy-backup + delete + move and retries IO errors 5x with backoff (a sync client may lock the file briefly).
- Recommendation: point the output at a *mirrored* Drive folder on the local disk if the streamed `G:` drive misbehaves.
- Status: fallback is code-reviewed only; record the real behavior here after `docs/manual-test.md` step 13.

## WPF in SDK-style net462 project

- `<UseWPF>true</UseWPF>` with `Microsoft.NET.Sdk` compiles XAML for `net462` (verified with SDK 10.0.405).

## Release CI: SHA-256 repo and `.pext` without Playnite

- The release workflow clones the tag with plain `git clone --depth 1 --branch <tag>` instead of `actions/checkout`, because this repo
  uses SHA-256 object ids and checkout's support for them was not verified (2026-12-18). GitHub itself hosts the repo fine
  (`git ls-remote` shows 64-char ids). If you switch to `actions/checkout`, test it on a throwaway tag first.
- `Toolbox.exe pack` needs a Playnite install, which CI runners lack. Verified on the v0.1.0 package (2026-12-18): a `.pext` is a deflate
  ZIP with the extension files at the root, named `<extension.yaml Id>_<version with dots replaced by _>.pext`.
  The workflow reproduces it with `Compress-Archive`. First CI release: install the `.pext` in Playnite once to confirm.
