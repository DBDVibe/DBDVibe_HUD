# DBDVibe HUD

Overlay for Dead by Daylight on Windows. Shows the match scoreboard info (perks,
items, offerings) on top of the game, cut from a screenshot taken while the game
scoreboard is open.

[English](README.md) | [Русский](README.ru.md)

![In game with the overlay](docs/screenshots/in-game.jpg)

No injection into the game, no memory reading, no network. Only standard Windows
APIs: screen capture, hotkeys and a layered window.

## Download

Grab an archive from [Releases](https://github.com/DBDVibe/DBDVibe_HUD/releases):

- **DBDVibeHud-portable.zip** — works out of the box, nothing to install.
- **DBDVibeHud-needs-dotnet.zip** — smaller; needs .NET 10 Desktop Runtime (x64).

Unpack anywhere and run `DBDVibeHud.exe`. Windows 10 (2004+) or Windows 11, x64.

## How to use

1. Run `DBDVibeHud.exe`. The app sits in the tray.
2. In a match, open the game scoreboard (Tab).
3. Hold Tab (default, 300 ms) — the app takes a snapshot. Or switch to Manual
   and press F4.
4. Press F2 — the overlay appears on top of the game for 5 seconds (adjustable).
   It does not take clicks or focus and is not in Alt+Tab.
5. Keys, modes and overlay style are set in the app window. The Coordinator edits
   capture zones and effects.

![Main window](docs/screenshots/main-window-en.png)

## Keys

Defaults: hold **Tab** — snapshot, **F2** — show, **F4** — manual snapshot.

- Keys are remappable: F1–F24, A–Z, 0–9, Enter, Space, Tab, Delete, Insert,
  Home, End, PageUp, PageDown, with Ctrl / Alt / Shift.
- Registration: **In game only** — keys work only when Dead by Daylight is the
  active window; **Global** — standard Windows hotkeys, work everywhere. Single
  Tab, Esc, Space, Enter, Insert, Delete are not allowed in Global mode.
- Text and UI language: English / Russian.

## What it does not do

- Does not inject into the game, read its memory or touch its files.
- Does not send anything anywhere; no network access.
- The captured frame lives in RAM only and is not written to disk.

## Settings

- `%APPDATA%\DBDVibeHud\config.json` — settings.
- `%APPDATA%\DBDVibeHud\layouts\` — layout profiles.
- `%APPDATA%\DBDVibeHud\layout_source.png` — last screenshot for the Coordinator.

![Coordinator](docs/screenshots/coordinator.png)

## License

MIT.
