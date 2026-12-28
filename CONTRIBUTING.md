# Taking part

Bug reports, translations, themes and code are welcome.

## Code

- C# 5 and .NET Framework 4.8: the compiler inside Windows builds it, so no newer language features (`$""`, `?.`, `=>` members).
- `.\build.ps1 -Test` must pass. The tests use invented files and an invented registry; they never touch your games.
- Every visible text lives in `src\lang\*.json`. The tests fail if a key is missing in one of the languages.
- Stores are only read. The launcher never changes files of a store or of a game, and never closes a game by force.
- Every effect that costs memory or graphics power needs its own switch in Settings, Performance.

## Where things are

| File | What it does |
|---|---|
| `Core.cs` | folders, log, JSON, settings, network |
| `Stores.cs`, `BattleNet.cs` | all stores and games from folders |
| `Lite.cs` | reading sqlite databases of stores with the sqlite of Windows |
| `Library.cs`, `Runner.cs` | the game list, starting games, play time |
| `Online.cs` | covers, descriptions, trailers, news |
| `StoreArt.cs` | the same from Epic, GOG, Microsoft and itch.io for games that Steam does not have |
| `Find.cs`, `Links.cs` | search in the list, Windows shortcuts |
| `Win.cs`, `Bars.cs`, `Backdrop.cs` | the window, menus, background |
| `Extras.cs`, `Saves.cs` | achievements, disk space, downloads, free games, copies of saves |
| `Crash.cs`, `Wishes.cs` | why a game crashed, wish list, music |
| `Away.cs`, `Played.cs` | Steam games that are not installed, time in games |
| `Emu.cs`, `Power.cs` | emulators, sleep and shutdown, battery of a laptop |
| `Help.cs` | questions, the check of what is wrong, "Do not disturb" |
| `Installed.cs`, `Guard.cs` | the line in "Installed apps", removing the launcher, return to the previous version |
| `Shots.cs` | the user's own screenshots |
| `Tint.cs` | the colour taken from a cover, snow |
| `Together.cs` | own sound output of a game, a program that starts together with it |
| `Picker.cs`, `Backup.cs`, `Updates.cs`, `Saver.cs` | choosing files with a controller, copy of the settings, new versions, the clock on a black screen |
| `Home.cs`, `GamePage.cs`, `Setup.cs`, `Tube.cs` | pages |
| `Pads.cs`, `Audio.cs` | controllers, sound, batteries |
| `pads.txt` | button layouts of known controllers, made by `tools\make-pads.ps1` |
| `Pictures.cs`, `Theme.cs` | pictures, demo art, colours |

## Releasing

Set `AppInfo.Repo` in `Core.cs` to `owner/name` of the repository: until then the launcher does not look for new versions. Raise `AppInfo.Version`, and name the tag the same way, for example `v1.1.0`. Say what is new in the texts `new.1.1.0.1`, `new.1.1.0.2` and so on, in every language. The file of a release has to be named `YakL.exe`, and its SHA-256 sum has to stay in the notes: the update checks the file, its name and its version, and refuses if anything differs.

## Adding a store

Write a class with `IStore` in `Stores.cs`: an id, a name and `Scan()` that returns games. Add it to `Stores.All` and add a test with sample files to `tests\Tests.cs`.

## Pictures for the README

`YakL.exe --snap <folder> --lang en` draws every page with the invented demo games. Please use it for new pictures.
