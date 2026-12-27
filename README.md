# DriversGet

DriversGet puts shortcuts to hardware vendors' driver tools in the Windows tray. The NVIDIA option can look up and download a Game Ready driver directly. Other buttons open vendor pages or utilities.

A successful download only means you received a file. Check the GPU model and Windows version before running the installer. If you have a laptop with manufacturer-specific drivers, check its support page too.

[How to run it](#run) · [How downloads work](#why-only-nvidia-auto-downloads) · [Build from source](#build)

## Install

Download the latest version from [GitHub Releases](https://github.com/Gorstaks/DriversGet/releases/latest), or install it with a package manager.

```powershell
# Scoop
scoop bucket add gorstaks https://github.com/Gorstaks/scoop-bucket
scoop install gorstaks/driversget

# Chocolatey (administrator PowerShell)
choco install gorstaks-driversget
```

Update with `scoop update gorstaks/driversget` or `choco upgrade gorstaks-driversget`.

## Features

- **NVIDIA** - looks up and **downloads the latest official Game Ready (DCH) driver
  directly** via NVIDIA's public driver lookup service, no browser required.
- **AMD** - opens AMD's official Auto-Detect / Adrenalin download tool.
- **Intel** - opens the Intel Driver & Support Assistant.
- **Windows Update** - opens the Windows Update settings page (chipset, audio,
  printer drivers etc.).
- **Official Links** menu - direct links to every vendor's official site and
  detection tool.
- **System tray** - minimizes to the tray; right-click for Open / Check Now /
  Settings / Exit.
- **Periodic check** - checks NVIDIA's latest version on an interval and shows a
  tray balloon when a newer driver is available.
- **Settings** - download folder, check interval, check-on-startup, start-minimized.
  Stored in `%APPDATA%\DriversGet\settings.ini`.

## Why only NVIDIA auto-downloads

NVIDIA exposes a stable public lookup service that returns a direct installer URL.
AMD (Cloudflare-protected), Intel, and Realtek do not offer a stable public
download API, so for those the app opens the official vendor tool/page instead of
scraping fragile URLs. For Realtek and other component-level drivers, use your
laptop or motherboard manufacturer's support site.

## Build

No Visual Studio, MSBuild, or dotnet SDK required - the app builds with the
in-box .NET Framework compiler (`csc.exe`).

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Output: `bin\DriversGet.exe` (plus `DriversGet.exe.config`).

## Run

```powershell
.\bin\DriversGet.exe
```

The window opens by default (set "Start minimized to tray" in Settings to launch
hidden). Closing the window hides it to the tray; use the tray icon's **Exit** to
quit fully.

## Project layout

```
src/
  Program.cs          App entry, single-instance guard, tray icon, periodic timer
  MainForm.cs         Main window: 2x2 supplier card grid, progress, log
  SettingsForm.cs     Settings dialog
  DriverSources.cs    Vendor links + NVIDIA driver lookup API
  Downloader.cs       Direct HTTP download with progress (no browser needed)
  AppSettings.cs      INI-style settings persistence
  SystemInfo.cs       WMI GPU/OS detection
  Theme.cs            TrimKit-style dark palette + styled controls
  CardPanel.cs        Rounded card panel
  App.config          Runtime config (TLS 1.2)
build.ps1             csc.exe build script
```

## Release and build dependencies

- **Dependencies:** Windows, PowerShell, and the .NET Framework 4.8 compiler (`csc.exe`); there are no NuGet packages.
- **Version:** update `version.txt`.
- **Build:** run `./build.ps1` in PowerShell from the repository root; it creates `bin\DriversGet.exe`.
- **Publish manually:** authenticate `gh` with `gh auth login`, then run `gh release create v<VERSION> bin\DriversGet.exe --title "DriversGet <VERSION>" --generate-notes`; alternatively create the tag/release in GitHub and upload the executable. Check workflow triggers before publishing manually.

## Code signing policy

Original project code is available under the [MIT license](LICENSE). Third-party components and artwork retain their own terms. See the [Code signing policy](SIGNING.md) for the proposed signing process, privacy information and removal instructions. No application has been submitted by this workflow. Existing downloads have not been signed through this workflow.

## Legal disclaimer

An incorrect driver can stop a device working or prevent Windows from starting. Confirm the device model, driver source and recovery options before installing a driver.

This project is provided as is. To the extent permitted by law, the authors and contributors disclaim warranties and liability for harm arising from its use. This notice does not change any applicable license or limit rights that the law protects.
