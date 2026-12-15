<p align="center">
  <img src="assets/muralis.svg" alt="Muralis logo" width="96" />
</p>

<h1 align="center">Muralis</h1>

<p align="center">
  A tray-first, multi-monitor wallpaper manager for Windows 11.
  <br />
  <a href="https://github.com/aetherishq/muralis/releases/latest"><img src="https://img.shields.io/github/v/release/aetherishq/muralis" alt="Latest release" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0-blue" alt="License GPL-3.0" /></a>
</p>

Muralis lives in the notification area and gives every monitor its own wallpaper setup — a fixed image, a local-folder slideshow, or a web source — with a display mode chosen per screen. The UI is built with WPF and Fluent design (Mica), and blends into Windows 11 Settings.

![Wallpapers page](assets/screenshots/Wallpapers.png)

## Features

- **Per-screen configuration** — each monitor gets its own source (fixed image, slideshow, or web) and its own display mode (fit by default, fill, stretch, center, tile; "Apply to all screens" copies one screen's mode to the others), or one unified setup for all screens (including span). The monitor selector mirrors your real desktop layout, with live thumbnails of the applied wallpapers.
- **Game-friendly** — wallpaper changes wait while a game, video or presentation is full screen (exclusive or borderless) and happen as soon as you leave it; images are composed off the UI thread and multi-screen changes are applied in one go. Can be turned off in Settings.
- **Docking-aware** — plugging or unplugging a monitor, docking a laptop, changing resolution or waking from sleep is picked up live: wallpapers are recomposed for the new layout without restarting. A screen seen through another dock port keeps its settings; a brand-new one gets the Windows default wallpaper until you configure it.
- **Slideshows** — from a local folder (shuffled or alphabetical, any interval) or from a random web source.
- **Web sources** — Bing image of the day (auto-refreshed) and Wallhaven out of the box. The Wallhaven form covers tags (every listed tag required, `-` to exclude), categories and content filters, and can **fit each screen automatically**: minimum resolution and orientation are computed per monitor at request time, so one source serves portrait images to portrait screens. Results are fetched a page at a time to respect API quotas.
- **Multiple instances** — add the same source several times with different settings (e.g. a `Wallhaven landscape` and a `Wallhaven portrait`), rename and duplicate them freely.
- **Custom sources** — any JSON API that returns an image URL works without recompiling: request URL + JSON path (e.g. `images[0].url`) + optional API-key header.
- **API keys** — stored once per provider in Settings, encrypted with Windows DPAPI (never in clear text on disk).
- **Save what you see** — keep the currently displayed web wallpaper from the tray menu or from the monitor selector, with its original file name, into a folder of your choice; click the notification, or the "Open folder" link in the settings window, to open that folder with the image selected.
- **Bilingual** — English and French, switchable at runtime; system, dark or light theme; optional start with Windows.

| Web sources | Settings |
| --- | --- |
| ![Web sources page](assets/screenshots/WebSources.png) | ![Settings page](assets/screenshots/Settings.png) |

## Installation

Download `Muralis-Setup-x.y.z.exe` from the [latest release](https://github.com/aetherishq/muralis/releases/latest) and run it — the installer is bilingual (English/French) and the app is self-contained, no runtime to install. An optional task starts Muralis with Windows, minimized to the tray.

Settings and caches live in `%LocalAppData%\Muralis` (per-user); uninstalling removes the app and its registry entries.

## A note on SmartScreen

Muralis releases are currently **not code-signed** — free open-source signing was
applied for, but the project is still too young to qualify. Windows SmartScreen may
therefore show a "Windows protected your PC" prompt when you run the installer: click
**More info → Run anyway**. SmartScreen reputation builds as clean downloads
accumulate, and code signing will be revisited as the project grows.

Muralis stores everything locally, sends no telemetry, and only contacts an image API
when you configure a web source. If in doubt, the source is right here — you can
[build it yourself](#building-from-source).

## Custom web sources

Any API that answers a GET request with JSON containing an image URL can feed a slideshow or a daily wallpaper. For example, NASA's Astronomy Picture of the Day:

| Field | Value |
| --- | --- |
| Request URL | `https://api.nasa.gov/planetary/apod?api_key=DEMO_KEY` |
| JSON path | `hdurl` |
| Type | Image of the day |

The optional header/key pair covers APIs that authenticate via an HTTP header (e.g. `X-API-Key`).

## Troubleshooting

Muralis keeps a log in `%LocalAppData%\Muralis\logs\muralis.log`: failed downloads (with the HTTP status, timeout or parsing error), images that could not be applied, and unexpected errors. Please attach it when reporting a bug.

Your settings live in `%LocalAppData%\Muralis\config.json`, with the previous version kept as `config.json.bak`. If the file is ever found damaged, it is set aside as `config.corrupt-<date>.json` instead of being overwritten.

## Building from source

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download) (Windows).

```powershell
git clone https://github.com/aetherishq/muralis.git
cd muralis
dotnet build src/Muralis/Muralis.csproj
dotnet test Muralis.slnx   # unit tests
```

The code is split in layers: `src/Muralis.Core` (`net10.0`, no Windows dependency: configuration, web sources, slideshows, cache), `src/Muralis.Presentation` (`net10.0`, view models and localized strings shared by every UI), `src/Muralis` (the WPF app, plus the Windows implementations of the core's desktop, image composition and secret storage interfaces) `src/Muralis.Linux` (the KDE Plasma backend of the upcoming Linux port) and `src/Muralis.Desktop` (the Avalonia app of that port, with offscreen UI tests). Everything but the WPF app builds and passes its tests on Linux: `dotnet test Muralis.Linux.slnf`.

To produce the installer (requires [Inno Setup 6](https://jrsoftware.org/isinfo.php)):

```powershell
.\installer\build.ps1   # publishes a self-contained single file and compiles dist\Muralis-Setup-x.y.z.exe
```

On Linux, `packaging/linux/build-appimage.sh` produces `dist/Muralis-x.y.z-x86_64.AppImage`, the Avalonia app (KDE Plasma 6 for now) with no .NET runtime to install.

## License

Muralis is free software, released under the [GNU General Public License v3.0](LICENSE). You may use, study, share and modify it; derivative works must remain open source under the same license.

## Acknowledgements

Muralis was co-developed with [Claude](https://claude.ai) (Anthropic), used as an
AI pair-programmer throughout its design and implementation.
