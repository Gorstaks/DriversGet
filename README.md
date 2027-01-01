# DriversGet

DriversGet scans Windows hardware, checks for driver packages and can install matching updates. The tray app also provides individual vendor tools.

See the [changelog](CHANGELOG.md) for release history. Version 0.1.2 fixes a false installation failure when a graphics installer keeps a temporary file open.

**[Download the portable ZIP](https://github.com/Gorstaks/DriversGet/releases/latest/download/DriversGet-net48.zip)** · [Driver scan](#hardware-scan-and-driver-installation) · [Gaming and repair](#gaming-and-repair) · [Build](#build)

Extract both files into one folder and run **DriversGet.exe**. Wait for the scan, review the list and choose **Update selected**. **Gaming and repair** is in the menu and starts with a read-only preview.

## Runtime

DriversGet is an AnyCPU Windows desktop app targeting **.NET Framework 4.8**. A PC with 4.8 or 4.8.1 needs no SDK or separate modern .NET desktop runtime. Keep the executable and its config together. Windows 7 SP1 and some older Windows Server installations require [Microsoft .NET Framework 4.8](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) first. Use a graphical desktop session. Windows Update, WMI, current root certificates and TLS support affect which downloads work.

## Install

The [latest release](https://github.com/Gorstaks/DriversGet/releases/latest) includes the portable ZIP, DriversGet.exe, DriversGet.exe.config and SHA256SUMS.txt. Compare the output of `Get-FileHash .\DriversGet-net48.zip -Algorithm SHA256` with the ZIP entry. GCenter retrieves the EXE and its configuration separately. If a previous attempt reported a missing configuration, refresh GCenter and retry DriversGet. Version 0.1.2 is unsigned. Package managers may take longer to receive updates.

Choose one installation method in PowerShell. Add the Gorstaks bucket once per Windows account, then run the install command.

**WinGet**

```powershell
winget install --id Gorstaks.DriversGet --exact --source winget
```

**Scoop**

```powershell
scoop bucket add gorstaks https://github.com/Gorstaks/scoop-bucket
scoop install gorstaks/driversget
```

**Chocolatey** (administrator PowerShell)

```powershell
choco install gorstaks-driversget
```

Use the same manager for updates.

- `winget upgrade --id Gorstaks.DriversGet --exact --source winget`
- `scoop update gorstaks/driversget`
- `choco upgrade gorstaks-driversget`

## Hardware scan and driver installation
DriversGet scans when it starts. It reads connected hardware directly from SetupAPI (tens of milliseconds), then checks sources in parallel and lists every update with a checkbox. Choose **Update selected** to install the checked rows one at a time. Installing needs administrator rights, so the app asks for elevation at launch. The full install log is at `%LOCALAPPDATA%\DriversGet\last-run.log`.

The scan can take several minutes. **Download listed** saves the packages found so far. Once the scan finishes, **Download all** saves all available packages regardless of checkboxes. Neither action installs or removes drivers. Vendor and catalog packages go to the configured download folder. Windows Update uses its own cache. Dell Command Update runs separately. The log records saved paths and errors.

### Driver sources

- **Graphics drivers** come from NVIDIA, AMD and Intel. See [GPU matching](#gpu-matching) for supported families and how to verify activation.
- **Intel networking** uses the official Wi-Fi, Ethernet and Bluetooth downloads. Intel Bluetooth is saved as a signed installer for manual setup.
- **Dell Command Update**, when installed, and the matching **ASUS** PRIME, TUF Gaming or ProArt motherboard catalog on Windows 11 x64. ASUS ZIPs require matching SHA-256 checksums.
- **Microsoft Update Catalog** is off by default. To enable it, select **Search Microsoft Update Catalog** in Settings, save and rescan. It checks every connected device with a usable hardware ID, including devices with working OEM drivers. Devices without drivers and those using Microsoft basic display, HD audio or Bluetooth drivers go first. Windows build numbers on these fallback drivers do not determine the version order of a vendor driver. For other installed drivers the catalog requires a higher four-part version for the same hardware ID. It ranks the matching results by version and checks architecture when fetching a package. Storage controller packages identified by the catalog title are download-only.
- **Windows Update** checks through the Windows Update Agent. **Skip Windows Update** and its Settings switch apply only to that source. The public catalog lookup continues independently.

Manufacturer lookups can send product information to vendors. Enabling the public catalog sends hardware IDs to Microsoft. DriversGet reuses successful catalog lookups in memory for 15 minutes and checks installed versions again on each scan. If Microsoft limits searches, the app pauses for two minutes before retrying. A partial scan may omit updates. See the log and rescan later. A package that Windows did not accept is marked unchanged and remains eligible for a later scan.

### GPU matching

On Windows 10 and 11 x64, DriversGet reads PCI vendor, device and subsystem IDs for display adapters and 3D controllers. It can identify a GPU even when Windows calls it Microsoft Basic Display Adapter. On hybrid laptops and multi-GPU desktops it checks each adapter and groups identical download URLs. Two different drivers can be appropriate for one laptop.

- **NVIDIA (10DE)** uses NVIDIA's PCI model table and Windows product lookup for supported GeForce, notebook, RTX and Quadro models. Only Windows packages are selected.
- **AMD (1002)** checks Radeon RX and PRO model pages and shared driver branches for recognized mobile, desktop and integrated Radeon IDs.
- **Intel (8086)** checks the Arc and Core Ultra, 11th–14th generation, or 7th–10th generation Windows graphics package according to the device ID.

PCI detection does not guarantee a direct package. Some IDs are shared across products, and laptop manufacturers may customize drivers. Check your computer maker's support page if a generic driver is unsuitable. Windows Update remains available independently. When a vendor version cannot be compared directly to a Windows driver version, the package may need inspection before eligibility is known.

**Update selected** checks the vendor executable signature and the signed display INF against the intended GPU and Windows model section. If a package cannot be unpacked, use **Download all** for manual setup. A companion audio driver cannot satisfy a graphics update. DriversGet checks the active display driver after installation. If Windows requests a restart, restart and rescan. You can also check **Device Manager → Display adapters → Properties → Driver** for the provider and version.

### Display changes

The main window adapts to resolution and scaling changes, including temporary low-resolution modes during graphics installation. It fits the current monitor's usable area and restores the preferred size when space returns. Keep `DriversGet.exe.config` next to the executable for per-monitor DPI support.

### Temporary cleanup warnings

If a driver helper still has a temporary file such as `NVI2.dll` open, DriversGet retries cleanup. If the file stays locked, the log records a **Temporary cleanup warning** with the folder path. Graphics activation checks still run. Check the **Active display driver** entry or Device Manager before retrying an installation. A cleanup warning alone does not require reinstalling the driver.

### Automatic cleanup after installation

After a successful **Update selected** batch on Windows build 14393 or later, DriversGet checks whether a newer OEM driver is active on the same healthy device. It skips cleanup on a failed batch or restart request. It keeps packages referenced by other devices, including disconnected ones. Before deleting an unused superseded OEM package, it exports a backup under `%LOCALAPPDATA%\DriversGet\DriverBackups`, verifies the INF hash and checks device bindings again. PnPUtil runs without force or uninstall options. Automatic cleanup may remove the previous rollback version from the Driver Store. Keep the backup for manual recovery.

Restart when requested and rescan to find any child devices exposed by a new driver. The separate cleanup tool in **Gaming and repair** has its own selection and rollback rules.

### Gaming and repair

Open **Gaming and repair** or launch `DriversGet.exe --repair`. The first scan is read-only. Nothing is selected. **Review as admin** starts a fresh preview under elevation. Check individual proposals and choose **Apply selected** to confirm a live run. **More tools** contains separate manual setup and Windows shortcuts.

- **DLL repair** checks file presence, PE structure and CPU architecture for common Visual C++ v14 and legacy DirectX components. Missing legacy DLLs are normal when no game requires them. Live repair downloads the corresponding Microsoft package, checks Authenticode and the publisher, runs setup and checks the files again. Visual C++ uses install or repair based on runtime registration. Legacy DirectX uses the June 2010 redistributable. The scanner cannot detect every type of corruption or replace game-specific DLLs. OpenCL is reported separately because the GPU vendor supplies its implementation.
- **Driver cleanup** is available on desktop Windows 10 version 1607 and newer. It only considers selected non-storage device classes with a matching original INF name, provider, class and hardware ID set. A newer signed version must be active on a healthy device. Bound packages and the newest unused rollback version are kept. Each selected package is exported under `%LOCALAPPDATA%\DriversGet\DriverBackups`. DriversGet checks the exported INF hash and rescans bindings before invoking PnPUtil without force or uninstall switches. Keep the backup for recovery through Device Manager.
- **Display repair** reads monitor preferences and enumerated modes. It accounts for rotation, prefers the current refresh rate and skips mirrored displays, remote sessions and servers. Live mode tests the requested setting with Windows before a temporary preview. Confirm within 15 seconds to save it. Otherwise DriversGet requests the original mode.

Run `powershell -NoProfile -ExecutionPolicy Bypass -File .\test-repairs.ps1` for offline dry-run tests. These compare driver, DLL metadata and display snapshots, simulate cleanup and mode selection and print the local repair plan. They do not download packages, invoke setup, remove drivers or change display modes.

### Compatibility checks

The Hardware tab shows the Windows product, build and native CPU architecture. Desktop and Server editions with the same build are distinguished by Windows product type. The public catalog requires a matching product and architecture. Legacy desktops and servers skip the Windows 10/11 desktop download paths. Windows Update evaluates applicability itself. For unpacked packages, Windows SetupAPI resolves the applicable INF models section before installation. Server fallback from third-party packs also requires a matching server or domain-controller section. Ambiguous offers can be skipped.

PnPUtil ranks signed packages and can stage a package without activating it. DriversGet does not force a downgrade or automatically restart. MSI-only packages, nested installers, some legacy devices and unrecognized Windows releases may lack a usable match. A release from a different driver branch may have a higher version number. Neither the first page of public catalog results nor vendor listings guarantee the newest release for every device. Live installation, removal and resolution changes have not been tested end to end. Review the dry run and prepare recovery options before applying changes.

### Manual Windows Update selection

Windows Update offers depend on the configured update service and may trail vendor releases. The batch requires a matching hardware ID and a higher four-part version or a missing driver. Version numbers across different driver branches may not indicate release order. Review the list before proceeding. Optional offers start unchecked. Firmware identified by class or title, interactive packages and unaccepted licenses require manual review.

Choose **Rescan as admin**, review the fresh selection, then **Install checked**. The app downloads and installs through Windows Update in sequence. Check Activity for failures. A restart request stops the batch without rebooting the PC. Restart manually and scan again. The tray timer only checks NVIDIA.

Run `powershell -ExecutionPolicy Bypass -File .\test-versions.ps1` after building to test version comparisons offline.

## Features
- **Automatic scan at launch** with an animated radar view, then a list of driver updates with checkboxes, a Select all toggle and one **Update selected** button with per-row progress.
- **System tray** - minimizes to the tray; right-click for Open / Check Now / Settings / Exit.
- **Periodic check** - checks NVIDIA's latest version on an interval and shows a tray balloon when a newer driver is available.
- **Settings** - download folder, check interval, check-on-startup, start-minimized, Windows Update on or off. Stored in `%APPDATA%\DriversGet\settings.ini`.
- **Menu** - Gaming and repair, Settings, install log and links to the NVIDIA, AMD and Intel download pages.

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
  UpdateCatalog.cs    Optional Microsoft Update Catalog
  GpuDrivers.cs       PCI graphics matching and activation checks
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
