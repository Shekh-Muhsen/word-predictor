# Word Predictor

**Word suggestions right beside your text cursor, in any Windows app.**
Type a few letters, then press <kbd>Tab</kbd> to take the top word, <kbd>Ctrl</kbd>+<kbd>1</kbd>…<kbd>9</kbd> to pick another, or click one. If you don't want any of them, just keep typing.

<p align="center">
  <img src="docs/demo.gif" alt="Animated demo: suggestions appear above the cursor while typing; Tab, Ctrl+4 and a mouse click each insert a word" width="820">
</p>

<p align="center"><sub>Real screenshot in Notepad:</sub><br>
  <img src="docs/notepad-screenshot.jpg" alt="Word Predictor suggestion bar above the cursor in Windows Notepad" width="520">
</p>

## Features

- **Works everywhere you type**: Notepad, Word, Outlook, browsers, chat apps, and so on. The bar follows the text cursor.
- **US and UK English dictionaries**, about 90,000 words, ranked by how common each word is. US mode hides British spellings (*colour, organise, centre*), UK mode hides American ones, and *Both* shows everything.
- **Keeps your capitals**: *Hel* → *Hello*, *HEL* → *HELLO*. Names keep theirs (*lon* → *London*).
- **Forgives typos**: a misspelt word (*helo*, *thier*, *recieve*) still gets suggestions, and the list stays up until you end the word, so you can still pick the word you meant.
- **Learns from you** (optional): words you pick often move up the list. It can also learn new words you type a lot, such as names or jargon.
- **Your own word list**: words you add are always suggested first.
- **Runs in the system tray**: it starts with Windows if you want it to, and you pause or resume it anywhere with <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>P</kbd>.
- **Private by design**: what you type never leaves your PC, it is never active in password boxes, and you can exclude apps such as your password manager.
- **Update notifications**: once a day it asks GitHub whether a newer version is out and, if so, shows a notification with a link to the download (turn it off on the General tab, or use *Check for updates* in the tray menu).
- **Looks native**: Windows 11 rounded corners, light and dark themes, and a horizontal or vertical layout, shown above or below the cursor.
- **বাংলা: type Banglish, get Bangla**: switch with <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>B</kbd>, type *ami tomake bhalobashi*, and pick from Bangla words found **by sound** in a 400,000-word dictionary (*valo*, *bhalo* and *bhaalo* all find ভালো; typos too: *protasa*, *pottasa* → প্রত্যাশা, *chad*, *chand* → চাঁদ). Conjuncts join on their own (*bondhu* → বন্ধু, *shikkha* → শিক্ষা). Output is **Unicode** or **SutonnyMJ (Bijoy ANSI)**, switched with <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>U</kbd>.

## বাংলা (Bangla) typing

| Action | Keys |
|---|---|
| Switch English ⇄ বাংলা | <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>B</kbd> (or F12 / Ctrl+Alt+Space, set on the বাংলা tab) |
| Switch Unicode ⇄ SutonnyMJ output | <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>U</kbd> (or Ctrl+Alt+S) |
| Take the highlighted Bangla word | <kbd>Space</kbd> (or <kbd>Tab</kbd>) |
| Pick another | arrow keys, <kbd>Ctrl</kbd>+<kbd>1</kbd>…<kbd>9</kbd>, or click |
| Type the English letters as typed | <kbd>Esc</kbd> |

In Bangla mode, the Banglish you type is shown in the suggestion bar (not in the app) until the word ends. The tray icon turns green (বা = Unicode, বি = SutonnyMJ).
The phonetic rules follow Avro: `T` ট, `Th` ঠ, `D` ড, `N` ণ, `Sh` ষ, `sh`/`S` শ, `R` ড়, `y` য় / য-ফলা, `w` ব-ফলা, `ng` ং, `Ng` ঙ, `^` ঁ, `:` ঃ, `rri` ঋ, `O` ও, `OI` ঐ, `OU` ঔ, `I` ঈ, `U` ঊ, `kkh`/`ksh` ক্ষ, `gg` জ্ঞ, ``t`` `` ৎ; a backtick stops two letters from joining. Digits type ০–৯ and `.` types । (both can be turned off).

**SutonnyMJ** output types Bijoy ANSI text, which only reads correctly in the SutonnyMJ font (installed with Bijoy). Set your document's font to SutonnyMJ. For the web, chat and email, use Unicode.

## Install

**Option A: download** the latest `WordPredictor-win-x64.zip` from [Releases](../../releases), unzip it, then run:

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

This installs it for your user only (no admin rights needed) into `%LOCALAPPDATA%\Programs\WordPredictor`. It also adds a Start Menu shortcut and an entry in *Settings → Apps*, then starts the app. The download is self-contained, so you don't need to install .NET.

**Option B: build from source** (needs the [.NET 10 SDK](https://dotnet.microsoft.com/download)):

```powershell
git clone https://github.com/Shekh-Muhsen/word-predictor.git
cd word-predictor
dotnet publish src\WordPredictor\WordPredictor.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -o publish
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

**Fonts:** put any `.ttf`/`.otf` files (for example your licensed `SutonnyMJ.ttf`) in a `fonts` folder next to `install.ps1` and the installer installs them for your user too. Fonts are not bundled in the release: SutonnyMJ/SutonnyOMJ belong to Bijoy (Ananda Computers).

**Uninstall:** use *Settings → Apps → Word Predictor → Uninstall*, or run `uninstall.ps1` (add `-KeepData` to keep your settings).

## Using it

| Action | Keys |
|---|---|
| Accept the highlighted (first) word | <kbd>Tab</kbd> (or <kbd>Enter</kbd> / <kbd>Insert</kbd>, set in Settings) |
| Pick word 2–9 | <kbd>Ctrl</kbd>+<kbd>2</kbd> … <kbd>Ctrl</kbd>+<kbd>9</kbd> |
| Pick with the mouse | Click the word |
| Ignore the suggestions | Keep typing; the list updates or disappears |
| Hide the list | <kbd>Esc</kbd> |
| Pause / resume | <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>P</kbd>, or the tray menu |
| Settings | Click the tray icon |

Keys like <kbd>Tab</kbd> are only captured **while the list is showing**. The rest of the time your keyboard works exactly as normal.

### Settings

| Tab | What you can change |
|---|---|
| General | On/off, dictionary (US / UK / Both), number of suggestions (1–9), letters typed before it shows, accept key, Ctrl+number picking, add a space after the word, **start with Windows**, start minimised to the tray, update notifications |
| Appearance | Horizontal or vertical, above or below the cursor, theme (Windows / light / dark), font size, opacity, key hints |
| My words | Your own words, learning on/off, forget everything learned |
| Privacy | Hide in password boxes, UI Automation on/off, apps to never run in |
| How it works | A short built-in guide |

Closing or minimising the settings window sends it back to the tray. To quit, use *Exit* in the tray menu.

## How it works

```mermaid
flowchart LR
    K[Key press in any app] --> H[Low-level keyboard hook]
    H -->|letters| B[Current word<br/>in memory only]
    H -->|space, Enter, arrows,<br/>click, window change| R[Reset]
    B --> E[Word engine<br/>prefix search + ranking]
    E --> C[Find the text caret<br/>Win32 → MSAA → UI Automation]
    C --> P[Suggestion bar<br/>never takes focus]
    P -->|Tab / Ctrl+N / click| S[Type the missing letters<br/>with SendInput]
```

1. **Watching the keyboard.** A Windows low-level keyboard hook (`WH_KEYBOARD_LL`) sees each key press and turns it into a character using your keyboard layout, so dead keys and AltGr keep working. Only the **unfinished word** is kept, in memory. Space, punctuation, <kbd>Enter</kbd>, arrow keys, mouse clicks and switching windows clear it.
2. **Finding words.** The word list is sorted, so a binary search finds every word that starts with what you typed. Each match is scored by how common the word is (`log10(frequency)`), plus a bonus for words you've picked before. The top 5 (or however many you chose) are shown.
3. **Finding the cursor.** No single Windows API reports the text cursor in every app, so it tries three in order:
   the **Win32 caret** (`GetGUIThreadInfo`, which covers classic apps like Notepad),
   the **MSAA caret object** (Office and many others),
   and **UI Automation text ranges** (Chrome, Edge, Electron, WPF and UWP apps).
   If all three fail, the bar appears by the mouse pointer.
4. **Showing the bar.** A borderless, top-most window with `WS_EX_NOACTIVATE`. It can be clicked but never takes keyboard focus, so you never lose your place.
5. **Typing the word.** When you accept a word, it sends only the missing letters with `SendInput`, plus a space if you want one. The app tags its own keystrokes so its hook ignores them. It still sees keys from the On-Screen Keyboard and similar tools.

### Where the dictionary comes from

`tools/build_dictionaries.py` builds `src/WordPredictor.Core/Data/words.tsv` from public GitHub sources:

- **[wooorm/dictionaries](https://github.com/wooorm/dictionaries)**: Hunspell `en` (US) and `en-GB` (UK). The script expands each root word with its prefix and suffix rules (`colour` → *colours, coloured, colouring, discoloured…*) and marks each word as US-only, UK-only or both. Words Hunspell flags as offensive are left out.
- **[hermitdave/FrequencyWords](https://github.com/hermitdave/FrequencyWords)**: how often each word appears in 50,000-word English subtitle data, used for ranking. British spellings that are rare in this data borrow the count of their US spelling (*colour* uses *color*'s), so both rank the same in their own mode.

To rebuild it, run `powershell -File tools\fetch_sources.ps1` (downloads the five source files), then `python tools/build_dictionaries.py`.

## Privacy

- What you type is only examined in memory, to find the current word. It is **never written to disk, logged or sent anywhere**. The only network request is the optional daily **update check**: an HTTPS request to `api.github.com` for the latest version number. Nothing you type, and no settings or word counts, are ever sent.
- With learning on, only **word counts** are saved (`%APPDATA%\WordPredictor\learned.json`), never sentences. Counts are only kept for words that are already in the dictionary. Learning new words is off by default. *My words → Forget everything learned* deletes the file.
- It never shows suggestions in password boxes, and it is turned off by default in KeePass, KeePassXC, 1Password, Bitwarden and Remote Desktop.

## Known limits

- Windows doesn't let a normal app read keys or type into apps **running as administrator**. Run Word Predictor as administrator too if you need that.
- Some apps draw their own text and report no cursor position, such as some games and terminals. In those, the bar appears by the mouse pointer. Add any app where it gets in the way to the excluded list.
- The exe isn't code-signed, so SmartScreen or antivirus software may warn the first time because it uses a keyboard hook.

## Project layout

```
src/WordPredictor.Core/   word engine + embedded dictionary (no Windows dependencies)
src/WordPredictor/        tray app: hooks, caret lookup, suggestion bar, settings
tests/                    xUnit tests for the engine and dictionary
tools/                    dictionary builder, icon and demo generators
install.ps1 / uninstall.ps1
```

```powershell
dotnet test
```

## License

[MIT](LICENSE) for the code. The word list comes from MIT/BSD-licensed Hunspell dictionaries and CC BY-SA 4.0 frequency data; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
