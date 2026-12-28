# Correcting a translation

German, French, Spanish, Portuguese, Polish, Ukrainian and Simplified Chinese were translated by a machine. If something sounds wrong, change the text in `src\lang\<code>.json` and open a pull request. Short texts are captions of buttons, so please keep them short.

# Adding a language

1. Copy `src\lang\en.json` and name it with the two-letter code of your language, for example `de.json`.
2. Translate the texts on the right side. Keep `{0}` where it is: a number or a name appears there.
3. `_name` is the name of the language in the menu. `_steam` is the name of the language on Steam (`german`, `french`, `polish`...), descriptions of games are requested in it. `_date` and `_dateYear` say how a date is written: `d. MMMM` gives "7. November", `d 'de' MMMM` gives "7 de noviembre".
4. To try it without building, put the file into a `lang` folder next to `YakL.exe` and restart the launcher.
5. Open a pull request with the file in `src\lang`.
