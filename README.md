# TileWindows

You have nine terminals open. Two are hiding behind your browser, and one has been compiling since Tuesday. Press F6.

![Eight scattered windows snap into a 4x2 grid when F6 is pressed](docs/demo.gif)

That's the app. Every open window on every screen snaps into a grid: 2 windows get half each, 8 become a 4×2 grid, 10 become rows of 4, 3 and 3. Minimized windows stay minimized, because they already gave up.

I made it because I run 8 to 10 coding sessions across two monitors and got tired of playing Tetris with title bars. Now I press one key.

## Get it

1. Download `TileWindows.exe` from [Releases](../../releases/latest). It's 39 KB. No installer, no account, no telemetry.
2. Run it. A tiny grid icon shows up in the tray.
3. Press F6.

Want it on every boot? Right-click the tray icon and tick **Start with Windows**.

SmartScreen will probably clutch its pearls, because the exe isn't code-signed (signing costs money and this is free). Click **More info**, then **Run anyway**. If you don't trust random exes from the internet, good instinct. The whole app is one C# file: read it, then run `build.cmd`, which compiles it in about two seconds with the compiler that already ships with Windows. The release exe is built from this exact code by [GitHub Actions](.github/workflows/build.yml).

Needs Windows 10 (1703 or newer) or Windows 11.

### Defender called it a trojan?

On some PCs, Microsoft Defender flags TileWindows as `Trojan:Win32/Cloxer`. That's a false positive. Defender sees a tiny unsigned exe it has never met, which starts with Windows and moves other apps' windows around. Moving windows around is the entire job.

Don't take my word for it:

- Read [`src/TileWindows.cs`](src/TileWindows.cs). There's no network code in it at all. It writes exactly two things: its own "Start with Windows" entry when you tick that box, and a test report in `%TEMP%` when you run it with `--dry-run` or `--only`.
- Check that your download is the file GitHub Actions built. Run `certutil -hashfile TileWindows.exe SHA256` and compare the result with the SHA-256 in the release notes.
- Or skip the trust exercise and run `build.cmd`. A file you compiled yourself is yours.

If Defender already deleted it, open Windows Security, go to **Virus & threat protection > Protection history**, pick the TileWindows entry and choose **Restore**.

From v1.0.1 the exe carries its name, version, publisher and icon, which makes a false alarm less likely. Until the file is code-signed, it can still happen.

## Options

```
TileWindows.exe --hotkey Win+F6     a different key (Ctrl, Alt, Shift and Win all work)
TileWindows.exe --gap 8             8 px of breathing room between windows
```

While it runs, F6 belongs to TileWindows. If you used F6 to jump to your browser's address bar, you'll survive, or pick another key with `--hotkey`.

Running the exe again while it's already running tiles once and exits, so you can bind it to a mouse button or a Stream Deck key too.

## What gets tiled

Every normal window that's open, not minimized, and on your current virtual desktop. Popups, dialogs and fixed-size windows are left alone. So are fullscreen games and videos: pressing F6 mid-match does nothing, so you can't tile your way out of a ranked game.

It only uses the boring official Windows APIs, `RegisterHotKey` and `SetWindowPos`. There's no keyboard hook, no injection and no fake key presses, so anti-cheat has no reason to care.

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

Windows keep roughly their place: whatever was near the top stays in the top row, left to right. Your taskbar is not touched.

## Build it yourself

```
build.cmd
```

No Visual Studio, no .NET SDK, no NuGet. It uses `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`, which is already on your PC. The whole app is [`src/TileWindows.cs`](src/TileWindows.cs).

To test changes without wrecking your own layout:

```
TileWindows.exe --dry-run          writes the plan to %TEMP%\TileWindows-report.txt and moves nothing
TileWindows.exe --only 1234,5678   tiles only these window handles and reports where each one landed
```

## Known limits

- Windows of apps running as administrator can't be moved by a normal app. That's Windows, not me. Run TileWindows as administrator if you want those tiled too.
- Some apps refuse to shrink below a minimum size. Open 15 of them on a laptop screen and they'll overlap a bit. At that point, that one's on you.
- A few ancient apps that aren't DPI-aware resize themselves after being moved.

## License

[MIT](LICENSE). Do whatever you want with it.
