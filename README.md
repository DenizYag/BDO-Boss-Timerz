# BDO Boss Timerz

A small Windows tray app that shows the next Black Desert Online world boss on the EU servers. It announces spawns by voice, shows the countdown on your taskbar and includes a custom timer for things like cooking or alchemy.

<p>
  <img src="docs/images/popup.png" width="384" alt="Boss list window">
</p>
<p>
  <img src="docs/images/taskbar.png" width="330" alt="Taskbar display">
  <img src="docs/images/alert.png" width="320" alt="Timer alert">
</p>

## Features

- **Tray icon** with the minutes until the next boss. It turns magenta at 15 minutes and red at 5 minutes.
- **Taskbar display** next to the clock with the next boss and your custom timer. You can drag it sideways or onto the taskbar of another screen.
- **Boss list** with upcoming spawns for today and tomorrow, plus active event bosses.
- **Voice announcements** 15, 10 or 5 minutes before a spawn and 5 seconds before the boss appears.
- **Custom timer** started with a global hotkey (Page Up by default). When it ends, an alert stays on top of the game until you dismiss it, and you can restart the timer from there.
- **Low resource use.** Nothing runs every second in the background; the app wakes up once a minute or when a reminder is due.

## Requirements

- Windows 10 or 11, 64-bit
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)

## Download

Get the latest `BdoBossTimerz-win-x64.zip` from [Releases](https://github.com/DenizYag/BDO-Boss-Timerz/releases), extract it to a folder of your choice and start `BdoBossTimerz.exe`. The .NET 10 Desktop Runtime must be installed.

## Build from source

```
git clone https://github.com/DenizYag/BDO-Boss-Timerz.git
cd BDO-Boss-Timerz
dotnet publish src/BdoBossTimerz -c Release -o dist
```

Start `dist\BdoBossTimerz.exe`. To start it with Windows, right-click the tray icon and select **Start with Windows**.

## Usage

- **Left-click** the tray icon or the taskbar display to open the boss list.
- **Right-click** either of them for the menu: reminder times, voice announcements, event bosses, taskbar display and autostart.
- **Custom timer:** in the boss list, select **Edit** under *My timer* to set a name, a duration (1 minute to 24 hours) and a hotkey. Press the hotkey to start the timer. Pressing it again while the timer runs only shows when it will be done.

The alert and the taskbar display can only appear over the game in windowed or borderless mode. Exclusive full screen covers them. The taskbar display hides itself while a full-screen app is in front, just like the taskbar.

While the app runs, the hotkey is reserved system-wide, so the key will not reach the game. Choose a key you don't need in the game.

## Schedule

The spawn times are in [`src/BdoBossTimerz/Data/schedule.json`](src/BdoBossTimerz/Data/schedule.json). Times are in the time zone given by `timeZone` (`Europe/Berlin`), not in your local time. The app converts them for you.

To change the schedule without rebuilding, put an edited `schedule.json` next to the exe and select **Reload schedule** in the menu. The sources for the current schedule are listed in [`docs/SOURCES.md`](docs/SOURCES.md).

## Boss portraits

The app draws its own badge for every boss. If you prefer the in-game portraits, create a `portraits` folder next to the exe and add PNG files named after the bosses in lowercase, with spaces and dashes replaced by underscores (`kzarka.png`, `golden_pig_king.png`, `rawr_rawr.png`). Portraits are not included in this repository because the artwork belongs to Pearl Abyss.

## Voice lines

The announcements are prerecorded clips in [`src/BdoBossTimerz/Voice`](src/BdoBossTimerz/Voice), generated with [ElevenLabs](https://elevenlabs.io). If a clip is missing, the app falls back to the built-in Windows voice.

After changing the schedule, generate the missing clips with an ElevenLabs API key in `ELEVENLABS_API_KEY`:

```
python tools/voice/generate.py --dry-run
python tools/voice/generate.py --voice Sarah
```

## Settings

Settings are stored in `%APPDATA%\BDO-Boss Timerz\settings.json`.

## Development

```
dotnet build
dotnet test tests/BdoBossTimerz.Tests
```

## License

[MIT](LICENSE). The voice clips were generated with ElevenLabs. Boss names and Black Desert belong to Pearl Abyss.

## Disclaimer

This is a fan project and is not affiliated with or endorsed by Pearl Abyss. Black Desert is a trademark of Pearl Abyss Corp.
