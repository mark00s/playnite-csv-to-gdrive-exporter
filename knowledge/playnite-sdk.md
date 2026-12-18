# Playnite SDK facts used by this plugin

Verified 2026-12-18 by reflection over `Playnite.SDK.dll` 6.19.0.0 and its `Playnite.SDK.xml` shipped with an installed Playnite,
and against the docs at https://api.playnite.link/ . NuGet package: https://www.nuget.org/packages/PlayniteSDK (latest 6.20.0 at that date).

## Plugin base

- `Playnite.SDK.Plugins.GenericPlugin(IPlayniteAPI api)`; `Properties = new GenericPluginProperties { HasSettings = true }`.
- Override `Guid Id` (the plugin's identity, e.g. for its settings folder). `extension.yaml` has its own, separate string `Id`.
- Hooks (virtual on `Plugin`): `OnLibraryUpdated(OnLibraryUpdatedEventArgs)`, `OnApplicationStarted(OnApplicationStartedEventArgs)`,
  `OnApplicationStopped(OnApplicationStoppedEventArgs)`, `GetMainMenuItems(GetMainMenuItemsArgs)` -> `IEnumerable<MainMenuItem>`.
  Docs: https://api.playnite.link/docs/tutorials/extensions/events.html , https://api.playnite.link/docs/tutorials/extensions/menus.html
- `MainMenuItem`: `Description`, `MenuSection`, `Icon` (strings), `Action` is `Action<MainMenuItemActionArgs>`.
  `MenuSection` starting with `@` places the item under the *Extensions* menu; `|` separates submenu levels.
- `Plugin.PlayniteApi` is a public field (not a property) of type `IPlayniteAPI`.

## Settings

- `ISettings : IEditableObject` + `bool VerifySettings(out List<string> errors)`.
- `Plugin.GetSettings(bool firstRunSettings)` -> `ISettings`; `GetSettingsView(bool)` -> `System.Windows.Controls.UserControl`.
- `LoadPluginSettings<T>()` returns null if never saved; `SavePluginSettings<T>(T)` writes JSON (Newtonsoft, public properties).
- `ObservableObject` (namespace `System.Collections.Generic`, shipped in the SDK) with `SetValue(ref field, value)`.
- `Playnite.SDK.RelayCommand` exists (used for the Browse button).
- `IDialogsFactory.SelectFolder()` -> `string` (null/empty when cancelled).
- Docs: https://api.playnite.link/docs/tutorials/extensions/pluginSettings.html

## Database

- `IPlayniteAPI.Database` is `IGameDatabaseAPI : IGameDatabase`. Collections are `IItemCollection<T>` (`ICollection<T>`):
  `Games`, `Sources` (`GameSource`), `Platforms`, `Genres`, `Tags`, `Categories`, `CompletionStatuses` (`CompletionStatus`), ...
- All of those items derive from `DatabaseObject` with `Guid Id` and `string Name`.

## Game fields (exact types)

| Field | Type | Notes |
|---|---|---|
| `Id` | `Guid` | from `DatabaseObject` |
| `Name` | `string` | |
| `GameId` | `string` | `new Game()` sets it to a random GUID string |
| `SourceId` | `Guid` | `Guid.Empty` if none |
| `PlatformIds`, `GenreIds`, `TagIds`, `CategoryIds` | `List<Guid>` | may be null |
| `IsInstalled`, `Hidden`, `Favorite` | `bool` | |
| `Added`, `LastActivity` | `DateTime?` | local time |
| `Playtime` | `ulong` | **seconds** (doc: "played time in seconds") |
| `PlayCount` | `ulong` | |
| `CompletionStatusId` | `Guid` | `Guid.Empty` if unset |
| `ReleaseDate` | `ReleaseDate?` | struct: `int Year`, `int? Month`, `int? Day`, `DateTime Date` |
| `UserScore`, `CommunityScore`, `CriticScore` | `int?` | 0-100 |

`Game` also has resolved properties (`Source`, `Platforms`, `Genres`, `CompletionStatus`, ...) that only work inside a running
Playnite; the exporter resolves ids itself via the database collections so it is unit-testable.

## Notifications and logging

- `PlayniteApi.Notifications.Add(new NotificationMessage(string id, string text, NotificationType type))`; `NotificationType.Info` / `Error`.
- `LogManager.GetLogger()` -> `ILogger` with `Info/Debug/Warn/Error/Trace(string)` and `(Exception, string)` overloads.
