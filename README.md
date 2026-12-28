<img src="docs/images/icon.png" width="96" alt="">

# YakL

**All your games and programs in one place. Light, calm and good-looking.**

[Русская версия](README.ru.md)

![YakL in motion](docs/images/demo.png)

Some games are in Steam, some in Epic, one is from GOG, and a few sit in that folder on drive D. YakL gathers them all on one beautiful screen with covers and trailers. Put your programs there too, and you can stop digging through folders and shortcuts.

If you like a clean desktop with nothing on it, this is for you: everything is in one launcher, in the order you choose.

And it is tiny: **one file of about 1 MB**. Nothing to install, no account, no ads, no statistics. It opens almost at once, and there is a light mode for slow PCs.

## What it can do

- **Finds your games by itself.** Steam, Epic Games, GOG, Xbox / Game Pass, Ubisoft Connect, EA app, Battle.net, Riot, Rockstar, Amazon and itch.io.
- **Takes games from anywhere else too.** Show it a folder, and every game inside gets its own card, with a cover, a description and a trailer if they can be found. No store needed.
- **Keeps programs next to games.** A browser, music, a chat: add whatever you open every day.
- **Lets you arrange everything.** Favourites, collections, your own names, covers and backgrounds. Seven themes and your own ones, three text sizes, nine languages.
- **Has something to say about each game.** Trailers, news, Steam achievements, hours played, a newer version. And when a game crashes, it tries to explain why in plain words.
- **Looks after your things.** It can copy your saves after you play, keeps a weekly copy of its settings, and warns you about mods that are older than the game.
- **Does not get in the way.** Settings show only the main things at first. What you turn off does not work at all.

**Have a controller?** A nice bonus: the whole launcher can be used with it, from the couch as well. Xbox, DualSense, DualShock 4, Nintendo and more than 800 other models work, and the screen shows the buttons of yours.

[Everything it can do](docs/FEATURES.md), with the beta functions: YouTube from the couch, emulators, volume and brightness inside a game.

| | |
|---|---|
| ![All games](docs/images/games.png) | ![Game page](docs/images/game.png) |
| ![Settings](docs/images/settings.png) | ![Four of the seven themes](docs/images/themes.png) |

*The games in the pictures are examples and the hours are made up; their covers and trailers belong to their owners. YakL contains no games, it shows what is installed on your PC.*

## A few words from the author

> Greetings, ladies and gentlemen!
>
> Let me say it right away: I am not a programmer, and I am far from all this. I do everything with the help of our beloved Claude, which makes me a vibe coder (not gay).
>
> I made this launcher for myself and for my own needs, and at first I had no plans to publish it anywhere. But when it was finished and I had used it for a while, I liked it so much that I decided to share the joy. I will simply be glad if it solves for someone the same problems that I was solving for myself.
>
> A feature of its own: games that were not downloaded from official sources can be added here too (greetings to the conquerors of the seas).
>
> I hope you like it and that it helps someone. If you have questions, write to me: I will be happy to help, and to change or add something for you.
>
> And once more: this program was first made for me personally, I am not a programmer and cannot do anything at all. So no complaints, please :)

## Install

You need 64-bit Windows 10 (version 1903 or newer) or Windows 11. Nothing else.

1. Download `YakL.exe` from the [Releases](https://github.com/YaK-ctrl/YakL/releases/latest) page.
2. Put it in any folder and start it.

Windows may say that the publisher is unknown: the program has no paid signature. The whole source code is here, and you can build the program yourself in a few seconds.

- **Portable:** an empty file `portable.txt` next to the program keeps all settings in that folder.
- **Remove:** "Installed apps" of Windows, or Settings → About → Remove the launcher.
- **Does not start or looks wrong:** after two failed starts it opens in safe mode by itself. By hand: `YakL.exe --safe`.

## Controls

| Action | Keyboard | Xbox | PlayStation |
|---|---|---|---|
| Select | Enter | A | ✕ |
| Back | Esc | B | ○ |
| More actions | M | X | □ |
| Search | F | Y | △ |
| Sections | Q / E | LB / RB | L1 / R1 |
| Page or letter | PgUp / PgDn | LT / RT | L2 / R2 |
| Quick menu | F10 | Menu | Options |
| Settings | F1 | | |
| Full screen | F11 | | |
| Open from anywhere | Ctrl + Alt + Home | | |

## Privacy

Everything is kept on your PC. The internet is used only for covers, descriptions, trailers, news, prices and new versions. One switch in Settings → Library turns the internet off completely.

<details>
<summary>Who is asked, and for what</summary>

- **Steam:** covers, descriptions, news, trailers, prices, reviews. For games from other stores and folders the name of the game is sent to its search. The button that takes your wish list sends the public number of your account, and only when you press it.
- **Epic Games, GOG, Microsoft, itch.io:** a picture, when Steam does not have the game. Epic Games also for free games, if you turn them on.
- **Apple Music search:** the name of the game, for the music on its page.
- **Google Translate:** news and descriptions that exist only in English, if you use another language. Has its own switch.
- **GitHub:** new versions of the launcher, and covers for games of emulators.

</details>

## Help

Something is wrong? Quick menu → Help → Check what is wrong. If that is not enough, open an issue and paste the details from Settings → About → Copy the details for a bug report. There are no folder paths in them, but names of games can appear: look through them first.

This is the first version. [What was checked on real hardware and what was not](docs/FEATURES.md#checked-and-not-checked).

## Build

```powershell
.\build.ps1          # out\YakL.exe
.\build.ps1 -Test    # the same and all tests
```

The C# compiler that is a part of Windows is used, so nothing has to be installed. See [CONTRIBUTING.md](CONTRIBUTING.md), [how to add a language](docs/TRANSLATING.md) and [how to make a theme](docs/THEMES.md).

## Licence

[MIT](LICENSE). The button layouts of controllers come from [SDL_GameControllerDB](https://github.com/mdqinc/SDL_GameControllerDB) (zlib license).

YakL is not affiliated with Valve, Epic Games, GOG, Microsoft, Sony, Nintendo, Google or any other company named here. Names belong to their owners.
