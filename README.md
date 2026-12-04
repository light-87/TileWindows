# TileWindows

Press **F6** and every open window on each screen snaps into an equal grid.

![Eight scattered terminal windows snap into a 4x2 grid when F6 is pressed](docs/demo.gif)

I usually have eight to ten terminal sessions and a couple of browser windows open across two monitors, and they always end up stacked on top of each other. TileWindows fixes that with one key. Each screen is split evenly between the windows that are open on it. Minimized windows are left alone.

| Windows on a screen | Layout |
|---|---|
| 1 | full screen |
| 2 | two halves |
| 3 | three columns |
| 4 | 2 × 2 |
| 6 | 3 × 2 |
| 7 | 4 on top, 3 below |
| 8 | 4 × 2 |
| 10 | 4, 3, 3 |

Windows keep roughly their place: the ones near the top stay in the top row, ordered left to right. The taskbar stays visible.

## Install

1. Download `TileWindows.exe` from [Releases](../../releases/latest). It's a single 17 KB file with no installer.
2. Run it. A small grid icon appears in the tray.
3. Press F6.

To start it at login, right-click the tray icon and tick **Start with Windows**.

Windows SmartScreen may warn about the exe because it isn't code-signed. Click **More info**, then **Run anyway**. Or build it yourself from the source in this repo, which takes about two seconds (see below). The release exe is built from this source by [GitHub Actions](.github/workflows/build.yml).

Requires Windows 10 (1703 or later) or Windows 11. It uses .NET Framework 4, which is already part of Windows.

## Options

```
TileWindows.exe --hotkey Win+F6     use another key (Ctrl, Alt, Shift and Win all work, e.g. Ctrl+Alt+T)
TileWindows.exe --gap 8             leave 8 px between windows and around the screen edges
```

While TileWindows runs, it owns its hotkey, so other apps stop seeing that key. With plain F6, that means F6 in your browser no longer jumps to the address bar. If you use F6 for something, pick another key with `--hotkey`.

Tray menu: **Tile windows now**, **Start with Windows** (keeps your `--hotkey` and `--gap`), **Exit**. Double-clicking the tray icon also tiles. Running the exe a second time while it's already running tiles once and exits, so you can also bind it to a mouse button or a Stream Deck key.

## Which windows count

A window gets a tile if it is:

- visible and not minimized
- on the current virtual desktop
- resizable (fixed-size dialogs are left where they are)
- a normal app window, not a popup, tool window or overlay

Fullscreen games and videos are left alone, and pressing the key while one is in front does nothing.

## Games and anti-cheat

TileWindows listens through the standard Windows `RegisterHotKey` API. It installs no keyboard hook, injects nothing into other processes and sends no fake key presses. It moves windows with `SetWindowPos`, the same call Windows' own snap uses.

## Build from source

```
build.cmd
```

That's it. It uses the C# compiler that ships with Windows (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`), so you don't need Visual Studio or the .NET SDK. The whole app is one file: [`src/TileWindows.cs`](src/TileWindows.cs).

For testing without touching your real windows:

```
TileWindows.exe --dry-run          writes the planned layout to %TEMP%\TileWindows-report.txt
TileWindows.exe --only 1234,5678   tiles only these window handles and reports where each landed
```

## Known limits

- Windows of apps running as administrator can't be moved by a normal app. Run TileWindows as administrator if you need them tiled too.
- Some apps have a minimum size, and they won't shrink below it. With many windows on a small screen, those windows may overlap a little.
- A few old apps that aren't DPI-aware may resize themselves after being moved.

## License

[MIT](LICENSE)
