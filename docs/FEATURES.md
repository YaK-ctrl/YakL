# Everything YakL can do

[Back to the short version](../README.md) · [Русская версия](FEATURES.ru.md)

- **Finds games by itself:** Steam, Epic Games, GOG, Xbox / Game Pass, Ubisoft Connect, EA app, Battle.net, Riot Games, Rockstar Games, Amazon Games, itch.io, and games you have added to Steam yourself. A newly installed game appears without a restart.
- **Finds games without a store:** show it a folder, and every game inside becomes a card. Any `.exe` or shortcut can be added by hand, and you can choose which file starts a game, with what options, and which program starts together with it. A single game can have its own desktop shortcut.
- **Programs too:** a browser, music or a chat from the Start menu, started from the couch.
- **Your own order:** favourites, collections, hidden games, own names and pictures.
- **Games that are not installed:** what you own in Epic and what you played in Steam, ready to be installed.
- **One card for one game,** even when it is installed in two places. You choose which copy starts.
- **Newer versions:** the page of a game says when Steam has an update waiting, or when the makers have released something newer than your copy. Nothing is updated by itself.
- **Mods older than the game:** a warning before it crashes because of them.
- **Time in games:** today, this week, this month and for every game.
- **Trailers in the background**, covers, descriptions, screenshots and news.
- **Steam achievements** with dates and rarity, downloads of Steam and Epic, and which games take the most disk space.
- **Copies of your saves** after playing, with a way back (off by default).
- **Search that forgives**: `rdr2`, `gta 5`, a wrong letter or a forgotten keyboard layout still find the game.
- **Wish list** with today's prices and discounts on Steam. One button takes the list from your Steam account.
- **Explains crashes** in plain words: a mod, an overlay, the graphics driver, not enough memory.
- **Release calendar** for the games from your wish list.
- **Tells who minimized your game:** a small note with the name of the program that came in front.
- **Starts without the administrator question** games that ask for it without a need. Turned on for each game.
- **Music on the page of a game:** your own files, the music from the folder of the game, or official 30-second samples of its soundtrack from Apple Music. It is found by itself and gives way to the sound of the trailer.
- **Free games** that Epic and Steam are giving away right now (off by default).
- **Works on slow PCs:** three ready presets, and every effect has its own switch.
- **Controllers:** Xbox, DualSense, DualShock 4, Nintendo (Bluetooth) and more than 800 other models work at once. The button pictures match your controller, and any button can be assigned.
- **A controller of an unknown maker:** it works in the launcher, and if games do not see it, the launcher suggests the free program [x360ce](https://www.x360ce.com/), which shows it to games as an Xbox one. It downloads nothing itself, it only opens the site.
- **DualSense and DualShock 4 «as Xbox»:** for old games that understand only Xbox controllers, with rumble. Turned on for each game and works only while it runs. Needs two free drivers, [ViGEmBus](https://github.com/nefarius/ViGEmBus) and [HidHide](https://github.com/nefarius/HidHide): the launcher opens their pages, you install them.
- **Several monitors:** take the full-screen launcher by its top edge and drag it to another one, or use the quick menu.
- **Comes back by itself:** if a new version of the launcher keeps crashing, the previous one returns.
- **Updates with one button:** the file is downloaded only when you say so, its SHA-256 sum is checked, and the launcher opens again as the new version. A short list says what is new.
- **Help inside:** answers to frequent questions, and a check of what is wrong: controller, internet, games, sound, disk space.
- **Settings that are easy to find:** search in them (also with the wrong keyboard layout), a mark on what you have changed, and a way back for each line.
- **Text in three sizes,** or the size chosen in Windows.
- **Do not disturb:** always or only during games, no messages that come by themselves.
- **Everything can be turned off:** each of these functions has its own switch, and what is off does not work at all.
- **Your screenshots:** made with Steam, the Game Bar, NVIDIA, AMD or GOG Galaxy, full screen from the menu of the game. Any of them can become its background.
- **Sound:** switch between headphones, speakers and TV from the couch, or give a game its own output that is switched back afterwards. Battery level of the controller and of Bluetooth headsets.
- **Laptops and handheld PCs:** their battery is in the top bar, and without a charger the trailers rest. Over a metered connection, such as a phone as a modem, they are not downloaded at all.
- **Yours to change:** seven themes, your own themes that can be shared as one file, a highlight that takes its colour from the selected game, cover size, background picture, snow.
- **Kind to your eyes and your screen:** darker in the evening, a black screen with a moving clock for OLED monitors and TVs, and margins for a TV that cuts off the edges.
- **No keyboard needed:** typing, choosing files and folders, sleep, restart and shutdown all work with a controller.
- **A copy of your settings** in one file, for a new PC. One more is made every week by itself, the five newest are kept.
- **Nine languages:** English, Russian, German, French, Spanish, Portuguese, Polish, Ukrainian and Simplified Chinese. The last seven were translated by a machine, corrections are welcome. [Adding a language](TRANSLATING.md) needs no programming.

**Beta, off by default** (Settings → Beta):

- **Volume and brightness in games:** hold a button and press the D-pad, the game stays open. On a DualSense it is the microphone button, on others Select / View, or choose the right stick. The brightness is changed in the monitor itself, if it allows that (DDC/CI), or on a laptop screen. The game sees these presses too, and in exclusive full screen the bar may stay invisible.
- **YouTube:** opens it in your browser and lets the controller drive the cursor. A video can go to a small window in the corner, over the launcher and games, and the last unfinished one can be continued. For this the browser window is started with a private connection that only the launcher can use. It is not used for signing in: Settings → Beta → Sign in to YouTube.
- **Emulators:** choose an emulator and a folder with your games. RetroArch, Dolphin, PCSX2, DuckStation, PPSSPP, RPCS3, Cemu, mGBA, melonDS, Ryujinx, xemu, Snes9x and Mesen are started in the right way at once. Zipped games are found too. No games or system files are included or downloaded.
- **Big button:** hold PS or Xbox to go from a game to the launcher and back.
- **Turn the PC off after downloads:** when Steam has finished everything, with a minute to cancel.
- **Heroic Games Launcher:** games installed with it.
- **Touch screens:** scroll with a finger. Taps work without it.
- **Screen readers:** Narrator, NVDA or JAWS is told what is chosen. Not tried with a real screen reader yet: please tell how it works for you.

![First start](images/start.png)

## Checked and not checked

Checked on real hardware: Steam games, games added to Steam by hand, Steam games that are not installed, games from folders, trailers, achievements, play time, prices of the wish list, the explanation of a crash, the YouTube section in Chrome, DualSense (connection and battery), the list of sound outputs, two monitors, Windows 11.
Checked only on sample data: volume and brightness from the controller, the brightness of a laptop screen, Epic, GOG, Xbox, Ubisoft, EA, Battle.net, Riot, Rockstar, Amazon, itch.io, Heroic, emulators, Xbox / Nintendo / other controllers, the big button, HeadsetControl, a running Steam download and turning the PC off after it, returning saves.
If something does not work for you, please open an issue and paste the details from Settings → About → Copy the details for a bug report. There are no folder paths in them, but names of games can appear: look through them first.
