# Rob Run Timers

Say it and the timer starts. A tiny always-on-top box for Windows with two game timers:

| Timer | Length | Say something like |
|---|---|---|
| Weed | 30 minutes | "I harvested the weed" |
| Tax | 60 minutes | "I took the tax" |

When a timer finishes you get a chime, a voice telling you what's ready and the row flashes. It keeps reminding you every 2 minutes until you start that timer again.

Free, no install, no account and no internet needed. Fan-made and not affiliated with any game.

## Download

1. Go to this repo's [Releases page](../../releases).
2. Download `RobRunTimers.zip` from the latest release.
3. Unzip it anywhere you like (Desktop, Documents or a games folder).

You need Windows 10 or 11. It uses the .NET Framework 4 that already comes with Windows.

The zip has `RobRunTimers.exe`, this README, the default settings file and the license.

Every release is built straight from this repo's source by GitHub Actions (see [`.github/workflows/release.yml`](.github/workflows/release.yml)), not on anyone's PC. Each release lists the SHA-256 of the zip and comes with a `RobRunTimers.zip.sha256` file. To check your download, run this in PowerShell in the folder you saved it to and compare the result with the release page:

```powershell
Get-FileHash RobRunTimers.zip -Algorithm SHA256
```

## Run it

Double-click `RobRunTimers.exe`. That's it. The box shows up on top of your game. Drag it wherever you want and it remembers the spot.

Exclusive fullscreen hides the box (the sounds and voice still play). Borderless or windowed shows it.

## Ways to start a timer

- **Say it.** Say the phrase when you harvest or collect.
- **Click a row.** One click starts it. Double-click restarts one that's already running.
- **Hotkeys.** `Ctrl+Alt+1` starts Weed and `Ctrl+Alt+2` starts Tax. They work while the game has focus.
- **Right-click the box** for every option: start, stop, voice on or off, test the alert, always on top, start with Windows, edit settings, reload settings, hide and exit.

Other things you can say: "start weed timer", "stop weed timer" and "timer check" (it reads out how long is left). Right-click and pick **What can I say?** for the full list.

Clicking the box never pulls focus away from your game.

## MIC ON / MIC OFF

The pill at the bottom of the box turns listening on or off. You can also use **Voice listening** in the right-click menu.

- **MIC ON**: the app listens for your phrases.
- **MIC OFF**: the app shuts down the speech recognizer and lets go of the microphone completely. It's just a click and hotkey timer then.

Your choice is saved, so it stays the same next time you open it. A fresh install starts with the mic on.

If the dot stays gray, check Windows Settings > Privacy & security > Microphone and make sure "Let desktop apps access your microphone" is on.

## What the voice feature does

It uses the English speech recognizer that's built into Windows (the `System.Speech` library). Recognition happens on your PC. The app itself has no networking code at all, and it doesn't record or save your voice. It only listens for the phrases in your settings file.

The alert voice uses the speech synthesizer built into Windows too. If your stream or Discord captures desktop audio they might hear it. Set `speak=off` for chime only.

If your Windows has no English speech recognizer, the clicks and hotkeys still work.

## Settings

Right-click the box and pick **Edit settings and phrases**. It opens `RobRunTimers.ini` in Notepad. Change what you want, save, then right-click and pick **Reload settings**.

A copy of the default file is in this repo as [`RobRunTimers.sample.ini`](RobRunTimers.sample.ini). The app creates its own `RobRunTimers.ini` the first time it runs.

Main settings:

| Setting | What it does |
|---|---|
| `voice` | `on` or `off`. Same as the MIC pill. |
| `confidence` | 0.50 to 0.95. Raise it (try 0.85) if timers start by accident. Lower it (try 0.65) if it keeps missing you. |
| `strict` | Talk filter that stops normal chatter from starting a timer. `off` is lightest, `lite` is the default and `full` is heaviest on CPU. |
| `speak` | Say the alert out loud when a timer finishes. |
| `confirm` | Say "Weed timer set" when it hears you. |
| `volume` | 0 to 100. |
| `remind_every_seconds` | How often to repeat the alert while a timer sits finished. 0 means alert once. |
| `opacity` | 30 to 100. |
| `always_on_top` | `on` or `off`. |

Each `[timer]` block has a `name`, `minutes`, `color`, `say` (what the alert voice says), `hotkey` and as many `phrase=` lines as you want. Add more `[timer]` blocks for more timers. Hotkeys can use `Ctrl`, `Alt`, `Shift` and `Win` plus a key, like `Ctrl+Alt+3` or `Ctrl+Shift+F5`.

## Files it writes

- `RobRunTimers.ini`: your settings.
- `RobRunTimers.state`: where the box sits and when running timers end, so they survive a restart.

Both go next to the exe. If that folder isn't writable they go in `%AppData%\RobRunTimers` instead.

**Start with Windows** is off unless you turn it on. When it's on, the app adds one entry for your user under the Windows "Run" startup key. Turning it off removes that entry. To uninstall, turn that off if you turned it on, then delete the folder.

## Windows might warn you

This app isn't code-signed (signing certificates cost money every year). Because of that, Windows SmartScreen may show **"Windows protected your PC"** the first time you run it, and some antivirus apps may flag it just because it's new and unsigned.

- Only run it if you downloaded it from the official [Releases page](https://github.com/ThisIsShran/rob-run-timers/releases). Copies posted anywhere else aren't from me, even if they look the same.
- If you did, click **More info** and then **Run anyway**.
- The full source code is right here, so anyone can read it or build it themselves (see below).

What the code does and doesn't do:

- It doesn't read game memory.
- It doesn't open, inject into or hook the game process.
- It doesn't send keys or clicks to the game.
- It doesn't read or capture your screen.
- It doesn't connect to the internet.

It's a normal always-on-top window that uses your microphone (only while the mic is on), standard Windows hotkeys and Windows' own speech features. Only a game's makers can say what their rules allow, so if a game bans overlays or timers, follow its rules.

## Build it yourself

You don't need to install anything. The build uses the C# compiler that ships with Windows.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

That builds `dist\RobRunTimers.exe` from `src\RobRunTimers.cs`. Add `-Logo` to redraw the logo and `logo\app.ico` first.

## What's in this repo

- `src\RobRunTimers.cs`: the whole app in one file.
- `build.ps1`: the build script.
- `logo\`: the icon and logo files.
- `RobRunTimers.sample.ini`: the default settings.
- `.github\workflows\release.yml`: builds and publishes each release.
- `LICENSE`: the MIT license.

## License

MIT. Use it, change it and share it. See [`LICENSE`](LICENSE).
