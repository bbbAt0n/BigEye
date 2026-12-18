# Big Eye

A small, good-looking hardware overlay for Windows 10 and 11. It sits on your desktop and shows **RAM**, **VRAM**, **CPU** and **GPU**, with a little alien that reacts to how hard your PC is working.

![Big Eye on the desktop](docs/images/overlay.png)

## Features

- **Four readings at a glance:** RAM and VRAM use, CPU and GPU temperature. Refreshed every 1.5 seconds.
- **Two styles:**
  - **Detailed:** tiles with icons, load percentage, a live graph, power draw and clock speed.
  - **Minimal:** just the numbers and slim bars.
- **Temperature colours:** green, then amber, then red as things heat up. CPU turns amber at 80 °C and red at 90 °C; GPU at 65 °C and 82 °C.
- **An animated mascot** (Detailed style) that reacts to your PC:

  ![The mascot's moods](docs/images/mascot-moods.png)

  | Mood | When | What it does |
  |---|---|---|
  | Sleepy | CPU and GPU load under 12% | Nods off and snores |
  | Calm | Normal use | Breathes, blinks, looks around |
  | Busy | Load 60% or more | Eyes wide, scans the screen |
  | Warm | A temperature turns amber | Fans itself, breaks a sweat |
  | Hot | A temperature turns red | Fans hard, trembles, steams |

  It waves hello when the overlay appears. It's drawn in code (no image files), only animates while visible, and uses very little CPU.
- **Adjustable transparency:** only the card's background fades; text and graphs stay solid.
- **Horizontal or vertical layout**, drag anywhere, snaps to screen edges, lockable, always on top, hides to the tray.

## Download and install

1. Download the latest zip from the [Releases](../../releases) page:
   - `BigEye-…-win-x64.zip`: small. Needs the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64). Windows asks to install it if it's missing.
   - `BigEye-…-win-x64-self-contained.zip`: bigger, but includes .NET, so it runs with nothing else installed.
2. Unzip it anywhere, for example `C:\Program Files\Big Eye` or a folder in your user profile.
3. Run `BigEye.exe` and click **Yes** on the administrator prompt.
4. **For CPU temperature,** install the free [PawnIO](https://pawnio.eu/) driver, then restart Big Eye. See [Why does it need…?](#why-does-it-need) below.

There's no installer. To uninstall, exit Big Eye and delete its folder, plus `%LOCALAPPDATA%\HardwareOverlay` for its settings.

### "Windows protected your PC"

Big Eye isn't code-signed yet, so Windows SmartScreen may warn the first time you run it. Click **More info**, then **Run anyway**. Some antivirus programs also flag hardware monitors in general, because they read sensors through low-level drivers. The source code is all here if you'd rather build it yourself.

## Usage

- **Drag** the card to move it. It snaps to the edges of the screen.
- **Right-click** the card, or the tray icon, for the menu:
  - Always on Top, Lock Position
  - Horizontal / Vertical Layout
  - Minimal / Detailed Style, Show Mascot
  - Transparency slider
  - Hide to Tray / Show Overlay, Exit
- **Left-click** the tray icon to show or hide the overlay.
- **Hover** over a value that shows `—` to see why it's missing.

Settings are saved to `%LOCALAPPDATA%\HardwareOverlay\settings.json`.

## Why does it need…?

- **Administrator rights:** Windows only lets programs read CPU temperature sensors with administrator rights. That's why Big Eye shows a UAC prompt each time it starts.
- **PawnIO:** the sensor library Big Eye uses ([LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)) reads CPU sensors through this small signed driver. Without it, RAM, VRAM and GPU still work, but CPU shows `—`.

Big Eye doesn't connect to the internet, collect data or send anything anywhere.

## Troubleshooting

Each time it starts, Big Eye writes every sensor it can see to `%LOCALAPPDATA%\HardwareOverlay\sensors.txt`, and errors to `error.log` in the same folder. The report holds hardware names and readings, nothing else; it's handy to attach to a bug report.

- **CPU shows `—`:** install [PawnIO](https://pawnio.eu/), and make sure you clicked **Yes** on the administrator prompt.
- **GPU or VRAM shows `—`:** look for your graphics card in `sensors.txt`. If it isn't there, update your GPU driver.
- **Wrong GPU shown** on a PC with built-in and dedicated graphics: Big Eye picks the card with a temperature sensor and the most memory. If it picks wrong, please open an issue with your `sensors.txt`.

## Build from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) or newer, on Windows.

```powershell
dotnet build HardwareOverlay.sln -c Release
```

The app is `src\HardwareOverlay\bin\Release\net8.0-windows\win-x64\BigEye.exe`. To debug, run Visual Studio as administrator.

To build the release zips (in `artifacts\`):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
```

`tools\MascotPreview` renders the mascot to PNG files without opening the overlay, which helps when changing how it looks or moves.

### Project layout

```
src/HardwareOverlay/
  App.xaml(.cs)                    startup, single instance, error logging
  Assets/BigEye.ico                application and tray icon
  MainWindow.xaml(.cs)             card, drag and snap, menu, transparency, tray
  Themes/Styles.xaml               colours, fonts, icons, tiles, menu and slider styles
  Controls/                        DetailTile, MetricCell, Sparkline, HoverHint, Mascot*
  ViewModels/OverlayViewModel.cs   formatted values, colours, mascot mood
  Services/HardwareMonitorService  sensor reading (LibreHardwareMonitorLib + Windows memory API)
  Services/SettingsService         JSON settings
  Services/TrayIconService         tray icon
tools/MascotPreview/               off-screen mascot renderer
scripts/publish.ps1                release zips
```

## Licence

- **Big Eye's code** is open source under the [MIT License](LICENSE).
- **The mascot is not.** The alien character, its design and the files that draw it are © bbbAt0n, all rights reserved. You can use and share Big Eye with it, but not use the character anywhere else. See [MASCOT-LICENSE.md](MASCOT-LICENSE.md).
- **Third-party components** keep their own licences; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
