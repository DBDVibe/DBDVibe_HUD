# DBDVibe HUD

[English](README.md) | [Русский](README.ru.md)

DBDVibe HUD — configurable overlay for Dead by Daylight players (Windows, C#/.NET 10, WinForms).

![In game with the overlay](docs/screenshots/in-game.jpg)

The goal of the project is a transparent and safe way to show in-game information about player
perks in an overlay layer, with predictable and safe tools and implementation methods, so the
program is legitimate for the game, the anti-cheat and the user. The app does not inject into the
game process, works only with a screen snapshot and standard Windows means, reacts only to keys
assigned by the user, does not touch the game's files or memory and does not depend on
anti-cheat changes or how it works. It does not run in the background on its own, does not send
files and does not scan the PC — the app is fully local.

The project is deliberately written in C# on .NET 10 and works on Windows only: WinForms gives
the window interface, and .NET calls Windows system functions (Win32/GDI) directly. This is a
deliberate step to avoid third-party libraries and implementations. The user can be sure the
program is safe.

- **WinForms** — Microsoft's classic technology for desktop windows on Windows.
- **GDI** — the standard Windows graphics subsystem (Graphics Device Interface).
- **Overlay layer** — a transparent window on top of all windows, made with standard Windows
  means: it takes no input, takes no focus, not in Alt+Tab. Windows Display Affinity (Windows 10
  version 2004 and newer) — choosing whether the layer is isolated from programs that capture the
  screen, image or screenshots.
- **Key registration** — two modes: "In game only" — standard Windows notifications about key
  presses with the process PID check; "Global" — via Windows system hotkeys.
- **Coordinator** — editor of capture and output image areas.
- **Screen snapshot** — to get an image with match information, the user opens the game Tab menu
  themselves.

## Download

[Releases](https://github.com/DBDVibe/DBDVibe_HUD/releases)

- **DBDVibeHud-portable.zip** (72 MB) — portable version, contains the libraries needed to run and
  work, does not require the installed .NET 10 package.
- **DBDVibeHud.zip** (1.8 MB) — uses the .NET 10 Desktop Runtime installed in Windows; if
  libraries are missing, Windows offers to install them from the official Microsoft website.

⚠️ .NET (C#) programs do not run from an archive — unpack the archive to a folder before running. The app requires no installation: run `DBDVibeHud.exe`.

<p align="center"><img src="docs/screenshots/main-window-en.png" alt="Main window"></p>

## How it works

- **Key registration** — two modes:
  - **"In game only"** — standard Windows notifications about key presses with the process PID
    check: SetWindowsHookEx and WH_KEYBOARD_LL. Windows reports key presses and releases to the
    app; the app compares them with the assigned keys and checks which window is open and active:
    if it is Dead by Daylight it does the action, if another window — nothing. The game still
    receives the press. Key codes are not saved or sent anywhere.
  - **"Global"** — via Windows system hotkeys. Windows registers the combination to the app and
    watches it in any program, telling the app on a press; the press is not blocked; a combination
    taken by another program is not given by Windows — the app warns; single Tab, Esc, Space,
    Enter, Insert, Delete without a modifier cannot be assigned. "Hold" with global registration
    switches to "Manual".
- **Mouse** — in "In game only" the Snapshot and Show keys also accept mouse buttons and the
  wheel: the same SetWindowsHookEx with WH_MOUSE_LL and the active window check; the game still
  receives the press. In "Global" the mouse is not available — RegisterHotKey does not support
  it.
- **Image capture** — a copy of the whole primary screen via GDI (like Print Screen) using BitBlt
  (instantly copies a rectangular area of pixels into a buffer for later processing and drawing)
  - **Manual** — capture on the Snapshot key (F4 by default)
  - **Hold** — capture on holding the Menu key (Tab by default) with a configurable delay of
    150–1500 ms. This method makes interaction with the program simpler.
- **Processing** — cutting areas out of the snapshot with .NET: scale, output size, frame,
  sharpness, animation, effects. Resamplers (Bicubic/Lanczos) and sharpening (Unsharp/CAS).
- **Image output** — the finished frame is shown and passed via UpdateLayeredWindow after the
  Show key (F2 by default) is pressed. With "Hide overlay from capture" the window is marked
  with Display Affinity — programs that capture the screen the standard Windows way (OBS and
  alike) will not record the overlay layer.
  With hardware capture using NVIDIA ShadowPlay in "game" mode the option does not apply (use
  "desktop recording" mode). I advise to remap the CapsLock key to the virtual F13 or F14 key
  through the registry. This makes life easier for a gamer in many tasks.
- **Coordinator** — layout profiles, "Panels" and "Figures" modes, areas and figures (position,
  size, shape), opacity, show time, sharpness, animations, frames and effects, screen snapshot
  and demo.
  - **Panels** — one area that splits the field into player rows 1-4
  - **Figures** — your own layout, with a template possible for each row.
  - **Snapshot** — slots 0–3 "Capture" and "Playback": the Playback buttons choose the snapshot
    opened in the editor and shown by the Play button; the Capture buttons choose the snapshot
    that provides the content of zones when playing. Slot 0 is the built-in base snapshot, slots
    1–3 are your own (files in `slots\`). "Capture screen" takes the current screen into the active
    slot; the paperclip opens your own screenshot (PNG/JPEG); the magnifier resets zoom and fits
    the snapshot into the window; "?" — help; grid — pixel grid; the bin clears the active slot;
    the folder opens the snapshot folder.

![Coordinator](docs/screenshots/coordinator-en.png)

## Keys

Three keys are set on the main window, the Capture card:

- **Snapshot key** — for the Manual capture method: screen snapshot on press (F4 by default).
- **Show key** — shows the panels on top of the game (F2 by default).
- **Menu key** — for the Hold method: the game scoreboard key, holding it takes a snapshot (Tab
  by default).

To assign a key, click its field and press the needed key or a combination with Ctrl, Alt or
Shift; Esc cancels, the cross clears the field. You can assign F1–F24, A–Z, 0–9 (numpad too),
Enter, Space, Tab, Delete, Insert, Home, End, PageUp, PageDown, Pause, ScrollLock, NumLock,
CapsLock and multimedia keys. Two plain keys without a modifier (for example, F+G) are not
supported.

With "In game only" registration the Snapshot and Show keys can also take mouse buttons and the
wheel: LMB, RMB, MMB, side buttons 4 and 5, wheel up/down, wheel tilt left/right. The Menu key
does not take the mouse: holding a mouse button in the Hold method is not supported.

## User data and storage

JSON files of settings and profiles, the full frame is kept in the app's RAM only, not written to
disk; it disappears when the app exits or is cleared. Auto cleanup can be enabled by a timer or
after a set number of outputs.

- `%APPDATA%\DBDVibeHud\config.json` — settings.
- `%APPDATA%\DBDVibeHud\layouts\` — layout profiles.
- `%APPDATA%\DBDVibeHud\layout_source.png` — the last snapshot for the Coordinator.
- `%APPDATA%\DBDVibeHud\slots\` — snapshots of slots 1–3 (`slot2.png`, `slot3.png`, `slot4.png`);
  slot 0 is the embedded base snapshot.

## License

MIT.
