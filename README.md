# Pedal Overlay

A Windows app for sim racers. It shows your throttle, brake, clutch, steering and force feedback as a live
widget, either **inside your VR headset** or in a small window on your desktop.

![The widget: input traces, pedal and FFB bars, ABS lights, the steering wheel with the current gear, and speed](docs/widget.png)

- **VR without extra tools.** The widget is a SteamVR overlay, so you don't need XSOverlay, OVR Toolkit or a
  desktop-mirroring app. Made for PS VR2 on PC; it works with any SteamVR headset.
- **Reads the game's telemetry** in 13 sims and switches automatically when you start one. In other games it reads
  your wheel and pedals directly.
- **Shows what you need to improve:** a pedal trace of the last few seconds, live bars, the FFB output with clipping
  in red, ABS and TC lights, a steering wheel that turns with yours, gear and speed.
- **A profile per game**, so the widget can sit in a different place in each car.
- **Placement from the keyboard** while you're in the headset, with the numpad.
- **Updates itself** when a new version is released.

## Install

1. Download `PedalOverlay-win-Setup.exe` from the [latest release](https://github.com/Vasyl-Obukh/sim-input-telemetry/releases/latest).
2. Run it. It installs for your user (no admin needed), adds Start menu and desktop shortcuts and starts the app.

The installer isn't code-signed, so Windows may show *"Windows protected your PC"* the first time. Click
**More info › Run anyway**.

If you'd rather not install anything, download `PedalOverlay-win-Portable.zip`, unzip it anywhere and run
`PedalOverlay.exe`. Everything the app needs is included; you don't need to install .NET.

**Updates:** the app checks GitHub every few hours (not while a game is running), downloads new versions in the
background and installs them when you exit it. **Settings › Updates** shows the version you have, checks on demand
and can restart into a downloaded update right away. Automatic updates can be turned off there.

**Uninstall** from Windows Settings › Apps. Your profiles stay in `%APPDATA%\PedalOverlay`; delete that folder to
remove them too.

## Supported games

| Game | What it reads | Setup in the game |
|---|---|---|
| Assetto Corsa | Shared memory | None |
| Assetto Corsa Competizione | Shared memory | None |
| Assetto Corsa EVO | Shared memory | None (early access: may need an app update after game patches) |
| Le Mans Ultimate | Built-in shared memory | Turn on shared memory in LMU's settings. No plugin is needed |
| iRacing | Live telemetry | None (on by default: `irsdkEnableMem=1` in `Documents\iRacing\app.ini`) |
| Automobilista 2 | Shared memory | Options › System › Shared Memory = **Project CARS 2** |
| Project CARS | Shared memory | Options & Help › Visuals › Hardware › **Use Shared Memory** = Yes |
| Project CARS 2 / 3 | Shared memory | Options › System › Shared Memory = **Project CARS 2** |
| Project Motor Racing | UDP telemetry, port 7576 | Settings › Preferences: UDP Enabled on, frequency 60, port 7576 |
| RaceRoom | Shared memory | None |
| F1 23 / 24 / 25 | UDP telemetry, port 20777 | Telemetry settings: UDP on, port 20777, 60 Hz, format matching the game year |
| Any other game | Your wheel and pedals, read directly (DirectInput) | Map the axes once on the **Devices** page |

The **Games & profile** page lists the same setup hints, and the status at the bottom of the settings window tells
you when a game is running but not sending data.

What each game reports differs:

- **Force feedback** comes from AC, ACC, AC EVO, LMU, RaceRoom and iRacing. It's drawn as a grey trace and a bar
  next to the pedal bars. The bar turns red while the output is at full scale, which is where your wheel clips, and
  stays red for 0.3 s so short clips are visible. The other games don't send FFB, so the bar shows "–" there.
- **ABS** markers on the brake trace and the ABS light come from every game except F1 (F1 cars have no ABS).
  **TC** comes from AC, ACC, AC EVO, LMU, RaceRoom and PMR.
- **Wheel rotation:** LMU, RaceRoom and iRacing report each car's steering range. For the others the wheel icon
  follows your physical wheel, using the *Base rotation* you set in the profile (lock to lock, as in your wheelbase
  software).

## How to use

### First start

Pedal Overlay lives in the notification area (the tray, bottom right). **Double-click** its icon to open settings;
**right-click** it to edit placement, show or hide the widget, switch profile or exit.

The settings window has these pages:

| Page | What it's for |
|---|---|
| **Widget** | What the widget shows: traces, bars, wheel, gear, speed, ABS/TC lights, background. A live preview plays a demo lap while no game is running. |
| **Placement** | Where the widget is in VR and on the desktop, its size and opacity, and *Start with SteamVR*. |
| **Games & profile** | Which games use the profile being edited, and setup hints for each game. |
| **Devices** | Map your wheel and pedal axes (used in games without telemetry), invert clutch per game, F1 port. |
| **Hotkeys** | Change any shortcut: click it and press the new keys. |
| **Updates** | Your version, check for updates, automatic updates on or off. |

The first three pages edit the profile picked at the top of the sidebar; the others apply to the whole app.

### In VR

1. Start SteamVR (on PS VR2: through the PlayStation VR2 app). Pedal Overlay connects within a few seconds. It
   never starts SteamVR itself.
2. Sit in your driving position and **recenter** in SteamVR. The widget is placed relative to that seated position,
   so recenter in the same place each time.
3. Press **Ctrl+Alt+E** for edit mode. The widget gets an orange border and a list of keys. Move it with the numpad,
   then press **Ctrl+Alt+E** again to save.

Turn on **Start with SteamVR** on the Placement page to have the app start whenever SteamVR does.

### On the desktop

The desktop widget is an always-on-top window over borderless or windowed games (not exclusive fullscreen). In edit
mode you can drag it with the mouse or use the same numpad keys. By default it hides while the VR overlay is active;
the Placement page can keep both on.

### Profiles

The first time you run a game, it gets its own profile copied from the default one. Each profile stores the widget's
VR and desktop placement and what the widget shows. Switch profiles from the tray menu or with **Ctrl+Alt+P**;
the app also switches by itself when you start a game.

**Wheel icon:** choose the formula or round wheel, or **Custom image** for a picture of your own wheel (PNG, JPG or
SVG, facing up, with the steering axis at the center).

### Hotkeys (defaults)

| Key | Action | When |
|---|---|---|
| Ctrl+Alt+E | Edit mode on/off (saves when you leave it) | always |
| Ctrl+Alt+H | Show/hide widget | always |
| Ctrl+Alt+P | Next profile | always |
| Num 8 / 2 / 4 / 6 | Move up / down / left / right | edit mode |
| Num 9 / 3 | Farther / closer | edit mode |
| Num 7 / 1 | Tilt | edit mode |
| Num / and Num * | Turn left / right | edit mode |
| Num + and Num − | Larger / smaller | edit mode |
| Num 5 | Reset position | edit mode |
| hold Ctrl | Small steps | edit mode |

The edit keys only reach Pedal Overlay while edit mode is on, so the numpad works normally in games the rest of the
time. Small steps use Ctrl rather than Shift because Shift changes what numpad keys send while NumLock is on.

## Run from the source code

You need Windows 10 or 11 (x64) and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/Vasyl-Obukh/sim-input-telemetry.git
cd sim-input-telemetry
dotnet run --project src/PedalOverlay.App
```

Other commands:

```powershell
dotnet build PedalOverlay.slnx            # build everything
dotnet test PedalOverlay.slnx             # run the tests
dotnet run --project src/PedalOverlay.App -- --demo   # widget plays a simulated lap
```

Command-line options for `PedalOverlay.exe`:

- `--demo` feeds a simulated lap to the real widget (desktop and VR). You don't need it to try settings: the preview
  in Settings plays the demo lap on its own while no game is running.
- `--minimized` starts in the tray without opening settings. *Start with SteamVR* uses this.

A copy started from the source code doesn't update itself. It shares settings and profiles with the installed app
(`%APPDATA%\PedalOverlay`), and only one of them can run at a time.

### Project layout

```
src/PedalOverlay.Core        input frames, history buffer, profiles and settings, placement math, game detection
src/PedalOverlay.Telemetry   one reader per game, DirectInput fallback, telemetry thread (TelemetryHub)
src/PedalOverlay.Render      SkiaSharp widget renderer and wheel pictures
src/PedalOverlay.VR          SteamVR overlay (Valve's openvr_api.cs) and Direct3D 11 texture upload
src/PedalOverlay.App         WPF tray app, settings window (WPF UI), desktop window, hotkeys, render loop, updates
tests/PedalOverlay.Tests     xUnit tests: packet parsers, shared-memory readers, profiles, placement, rendering
tools/layout-gen             C/C++ programs that generate struct offsets from the games' SDK headers
tools/wheel-art              draws the built-in wheel pictures
tools/app-icon               writes app.ico from the app's icon drawing
scripts/pack.ps1             builds the installer and portable zip (Velopack)
third_party/openvr           openvr_api.dll (BSD-3-Clause)
```

`src/PedalOverlay.Telemetry/Layouts/GameLayouts.g.cs` is generated; see [tools/layout-gen/README.md](tools/layout-gen/README.md).

### Making a release

Releases are built by GitHub Actions (`.github/workflows/release.yml`). Push a version tag:

```powershell
git tag v0.2.0
git push origin v0.2.0
```

The workflow runs the tests, builds a self-contained app, packs it with [Velopack](https://velopack.io) and
publishes a GitHub release with the installer, the portable zip and the update packages. Installed copies pick it up
on their next check. A tag with a suffix, like `v0.3.0-beta.1`, makes a pre-release, which installed copies don't
update to.

The repository has to be public for installed copies to see new releases without a GitHub token.

To build the same files locally, install the Velopack CLI (`dotnet tool install -g vpk`) and run
`./scripts/pack.ps1 -Version 0.2.0`. They go to `artifacts/releases`.

## Known limitations

- The desktop window doesn't show over games in exclusive fullscreen. In VR this doesn't matter.
- AC EVO is in early access and its shared memory has changed between versions. If values look wrong after a
  patch, the layout needs regenerating.
- Clutch direction in the original AC is inverted by default. If a game shows 100% clutch with the pedal released,
  tick it under *Invert clutch* on the Devices page.
- The FFB scale is documented only for RaceRoom (±1 = full scale); the other games are assumed to use the same scale.
  If a game sends larger values, the trace scales itself and the bar stops turning red.
- F1, iRacing and PMR send 60 samples per second, so their traces are coarser than the shared-memory games
  (about 250 per second).
- Project Motor Racing's telemetry format isn't officially documented; the app follows CrewChief's decoder. PMR
  doesn't report the wheel's range.

## License

[MIT](LICENSE): anyone can use, change and share the code. Third-party components and their licenses are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Game names are used only to identify the games the app reads
telemetry from; this project isn't affiliated with any of them.
