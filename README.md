# DriversGet

DriversGet scans Windows hardware, checks for driver packages and can install matching updates. The tray app also provides individual vendor tools.

**[Download the portable ZIP](https://github.com/Gorstaks/DriversGet/releases/latest/download/DriversGet-net48.zip)** · [Driver scan](#hardware-scan-and-driver-installation) · [Gaming and repair](#gaming-and-repair) · [Build](#build)

Extract both files into one folder and run **DriversGet.exe**. Choose **Gaming and repair** for a read-only preview or **Save Intel / Realtek** for downloads without installation. **Auto update** can change drivers after confirmation.

## Runtime

DriversGet is an AnyCPU Windows desktop app targeting **.NET Framework 4.8**. A PC with 4.8 or 4.8.1 needs no SDK or separate modern .NET desktop runtime. Keep the executable and its config together. Windows 7 SP1 and some older Windows Server installations require [Microsoft .NET Framework 4.8](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) first. Use a graphical desktop session. Windows Update, WMI, current root certificates and TLS support affect which downloads work.

## Install

The [latest release](https://github.com/Gorstaks/DriversGet/releases/latest) includes the portable ZIP, DriversGet.exe, DriversGet.exe.config and SHA256SUMS.txt. Compare the output of `Get-FileHash .\DriversGet-net48.zip -Algorithm SHA256` with the ZIP entry. GCenter retrieves the EXE and its configuration separately. If a previous attempt reported a missing configuration, refresh GCenter and retry DriversGet. Version 0.0.2 is unsigned. Package managers may take longer to receive updates.

```powershell
# Scoop
scoop bucket add gorstaks https://github.com/Gorstaks/scoop-bucket
scoop install gorstaks/driversget

# Chocolatey (administrator PowerShell)
choco install gorstaks-driversget
```

Update with `scoop update gorstaks/driversget` or `choco upgrade gorstaks-driversget`.

## Hardware scan and driver installation

Choose **All devices > Scan hardware**. The first list shows Windows Update offers only. **Hardware and IDs** shows connected devices and problem codes.

### Download without installing

Choose **Save Intel / Realtek** and a destination. DriversGet checks Intel network hardware and retrieves applicable distribution packages from Intel Download Center. These packages cover multiple adapters. On modern Windows the app uses the system curl client for Intel product pages, with .NET HTTP as a fallback. Intel Bluetooth is saved as a signed installer for manual setup. Wi-Fi and Ethernet ZIPs need an INF match and a valid catalog signature before Auto update will install anything.

For Realtek devices, the app sends hardware IDs to the Microsoft Update Catalog, merges results across IDs for each device and tries newer Realtek releases in descending version order. It saves a CAB after verifying a matching, signed INF for the running OS. This does not bypass Realtek website agreements. The result can differ from the latest generic release on Realtek.com.

### Gaming and repair

Open **Gaming and repair** or launch `DriversGet.exe --repair`. The first scan is read-only. Nothing is selected. **Review as admin** starts a fresh preview under elevation. Check individual proposals and choose **Apply selected** to confirm a live run. **More tools** contains separate manual setup and Windows shortcuts.

- **DLL repair** checks file presence, PE structure and CPU architecture for common Visual C++ v14 and legacy DirectX components. Missing legacy DLLs are normal when no game requires them. Live repair downloads the corresponding Microsoft package, checks Authenticode and the publisher, runs setup and checks the files again. Visual C++ uses install or repair based on runtime registration. Legacy DirectX uses the June 2010 redistributable. The scanner cannot detect every type of corruption or replace game-specific DLLs. OpenCL is reported separately because the GPU vendor supplies its implementation.
- **Driver cleanup** is available on desktop Windows 10 version 1607 and newer. It only considers selected non-storage device classes with a matching original INF name, provider, class and hardware ID set. A newer signed version must be active on a healthy device. Bound packages and the newest unused rollback version are kept. Each selected package is exported under `%LOCALAPPDATA%\DriversGet\DriverBackups`. DriversGet checks the exported INF hash and rescans bindings before invoking PnPUtil without force or uninstall switches. Keep the backup for recovery through Device Manager.
- **Display repair** reads monitor preferences and enumerated modes. It accounts for rotation, prefers the current refresh rate and skips mirrored displays, remote sessions and servers. Live mode tests the requested setting with Windows before a temporary preview. Confirm within 15 seconds to save it. Otherwise DriversGet requests the original mode.

Run `powershell -NoProfile -ExecutionPolicy Bypass -File .\test-repairs.ps1` for offline dry-run tests. These compare driver, DLL metadata and display snapshots, simulate cleanup and mode selection and print the local repair plan. They do not download packages, invoke setup, remove drivers or change display modes.

### Auto update

Choose **Auto update**, approve elevation if prompted, then confirm in the administrator window. This operation is independent of the manual checkboxes. Save your work and prepare recovery options first. Expect large downloads and possible network or display interruptions. Check **Activity** for errors. Restart manually if requested and scan again.

1. **Manufacturer sources.** On x64 Windows 10 and 11, DriversGet checks matching GeForce RTX, desktop Radeon RX and Intel network hardware. It parses official links, extracts supported packages and checks their INF files. It also checks Dell Command Update when installed or the matching ASUS PRIME, TUF Gaming or ProArt motherboard catalog on Windows 11 x64. ASUS ZIPs require matching SHA-256 checksums. Direct links can be unavailable or change. Realtek downloads requiring an agreement or CAPTCHA remain manual. Realtek hardware can still receive OEM and Microsoft packages.
2. **Microsoft fallback.** The app queries the public Microsoft Update Catalog for PCI, USB, HD Audio and selected missing ACPI hardware IDs, then checks recommended offers from the configured Windows Update service. A device whose installed version changed during an earlier stage is protected from later offers in the same run. Public queries send hardware IDs to Microsoft and manufacturer lookups can send model information. On managed systems, check whether public catalogs are permitted.
3. **Optional last resort.** After elevation, choose automatic Snappy downloads or an extracted local folder before pressing Auto update. Only devices still missing a driver (code 28) qualify. Automatic mode reads Snappy Driver Installer Origin torrent metadata over HTTPS. A checksum-pinned aria2 client fetches the indexes via BitTorrent, then requests packs matching missing hardware IDs. Peers can see your IP and your PC may upload data. DriversGet checks the archive and extracted drivers itself without launching the SDIO installer. No automatic Snappy downloads on ARM64. Archive extraction uses a hash-pinned 7zr when needed.

### Compatibility checks

The Hardware tab shows the Windows product, build and native CPU architecture. Desktop and Server editions with the same build are distinguished by Windows product type. The public catalog requires a matching product and architecture. Legacy desktops and servers skip the Windows 10/11 desktop download paths. Windows Update evaluates applicability itself. For unpacked packages, Windows SetupAPI resolves the applicable INF models section before installation. Server fallback from third-party packs also requires a matching server or domain-controller section. Ambiguous offers can be skipped.

PnPUtil ranks signed packages and can stage a package without activating it. DriversGet does not force a downgrade or automatically restart. MSI-only packages, nested installers, some legacy devices and unrecognized Windows releases may lack a usable match. A release from a different driver branch may have a higher version number. Neither the first page of public catalog results nor vendor listings guarantee the newest release for every device. Live installation, removal and resolution changes have not been tested end to end. Review the dry run and prepare recovery options before applying changes.

### Manual Windows Update selection

Windows Update offers depend on the configured update service and may trail vendor releases. The batch requires a matching hardware ID and a higher four-part version or a missing driver. Version numbers across different driver branches may not indicate release order. Review the list before proceeding. Optional offers start unchecked. Firmware identified by class or title, interactive packages and unaccepted licenses require manual review.

Choose **Rescan as admin**, review the fresh selection, then **Install checked**. The app downloads and installs through Windows Update in sequence. Check Activity for failures. A restart request stops the batch without rebooting the PC. Restart manually and scan again. The tray timer only checks NVIDIA.

Run `powershell -ExecutionPolicy Bypass -File .\test-versions.ps1` after building to test version comparisons offline.

## Features

- **NVIDIA** - looks up and **downloads a newer matching GeForce RTX Game Ready (DCH) driver
  directly** via NVIDIA's public driver lookup service, no browser required.
- **AMD** - opens AMD's official Auto-Detect / Adrenalin download tool.
- **Intel** - opens the Intel Driver & Support Assistant.
- **All devices** - hardware inventory, automatic updates and manual Windows Update selection.
- **Official Links** menu - direct links to every vendor's official site and
  detection tool.
- **System tray** - minimizes to the tray; right-click for Open / Check Now /
  Settings / Exit.
- **Periodic check** - checks NVIDIA's latest version on an interval and shows a
  tray balloon when a newer driver is available.
- **Settings** - download folder, check interval, check-on-startup, start-minimized.
  Stored in `%APPDATA%\DriversGet\settings.ini`.

## Individual vendor buttons

The NVIDIA card can download a matching Game Ready driver. The AMD and Intel cards open the vendor tools. These buttons are independent of Auto update.

## Build

No Visual Studio, MSBuild, or dotnet SDK required - the app builds with the
in-box .NET Framework compiler (`csc.exe`).

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Output: `bin\DriversGet.exe` (plus `DriversGet.exe.config`).

### Optional live Snappy test

Run `powershell -ExecutionPolicy Bypass -File .\test-snappy.ps1 -AllowPeerTraffic` after building. This opt-in test downloads the battery index and matches a sample ACPI ID, checks the resulting archive and removes its temporary files. BitTorrent peers can see your IP and receive data. No installation routine runs.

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
  WindowsTarget.cs    OS identity and native INF model selection
  Hardware.cs         WMI inventory and driver version comparisons
  CatalogForm.cs      Manual and automatic update controls
  DriverPipeline.cs   Source order, signature checks and installation
  DirectDrivers.cs    Chipmaker download links
  AsusCatalog.cs      Motherboard packages
  DeviceCatalog.cs    Microsoft Update Catalog
  WindowsDriverCatalog.cs  Windows Update Agent
  Packages.cs         Package extraction and Snappy acquisition
  RepairForm.cs       Repair preview, confirmation and signed downloads
  RepairPlan.cs       Runtime checks and package repair
  DisplayRepair.cs    Preferred mode discovery and timed preview
  ObsoleteDriver.cs   Driver eligibility, backup and removal
  Downloader.cs       Direct HTTP download with progress (no browser needed)
  AppSettings.cs      INI-style settings persistence
  SystemInfo.cs       WMI GPU/OS detection
  Theme.cs            TrimKit-style dark palette + styled controls
  CardPanel.cs        Rounded card panel
  App.config          Runtime config (TLS 1.2)
build.ps1             csc.exe build script
```

## Release and build dependencies

- **Dependencies:** Windows, PowerShell, and the .NET Framework 4.8 compiler (`csc.exe`); the build uses the 4.8 targeting pack or restores checksum-pinned Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3 from NuGet into bin. This package is only needed to compile.
- Keep `version.txt`, the assembly and file versions, the SignPath metadata check, `.github/signpath/artifact.xml` and signing policy in sync.
- Add a release note under `release-notes/v<VERSION>.md`. The release workflow builds on Windows, runs offline checks, and publishes the EXE, its matching .config file, the portable ZIP and SHA-256 checksums for new versions on the default branch. Existing releases are preserved.

## Code signing policy

Original project code is available under the [MIT license](LICENSE). Third-party components and artwork retain their own terms. See the [Code signing policy](SIGNING.md) for the proposed signing process, privacy information and removal instructions. No application has been submitted by this workflow. Existing downloads have not been signed through this workflow.

## Legal disclaimer

An incorrect driver can stop a device working or prevent Windows from starting. Confirm the device model, driver source and recovery options before installing a driver.

This project is provided as is. To the extent permitted by law, the authors and contributors disclaim warranties and liability for harm arising from its use. This notice does not change any applicable license or limit rights that the law protects.
