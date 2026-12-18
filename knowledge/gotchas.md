# Gotchas

## NU1301 "local source ... does not exist" on restore

- Symptom: `dotnet build` fails at restore with NU1301 pointing at `...\Godot\mono\GodotNuGetFallbackFolder`.
- Cause: a user-level config (`%APPDATA%\NuGet\config\*.config`) adds a `fallbackPackageFolders` entry that no longer exists.
  `<clear/>` under `packageSources` alone does not help.
- Fix: repo `nuget.config` clears both `fallbackPackageFolders` and `packageSources`.
  Diagnose with `dotnet nuget config paths`.
- Ref: https://learn.microsoft.com/nuget/reference/nuget-config-file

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
