# DriversGet changelog

## [Unreleased](https://github.com/Gorstaks/DriversGet/compare/v0.1.2...main)

## Release history

Dates follow the tagged commits. Each version links to its Git changes.

### [0.1.2](https://github.com/Gorstaks/DriversGet/compare/v0.1.1...v0.1.2) (2026-12-29)

- Refit the main window when resolution, monitor scale or desktop work area changes. Preserve the preferred size across temporary display resets and keep mouse targets aligned on small screens.
- Fixed a false installation failure when a driver helper held a temporary file such as NVIDIA's `NVI2.dll` open. DriversGet retries cleanup and logs persistent locks as warnings so it can still verify the active display driver.
- Added a regression test that locks a temporary DLL and verifies cleanup after the lock is released.

[Release notes](release-notes/v0.1.2.md)

### [0.1.1](https://github.com/Gorstaks/DriversGet/compare/v0.1.0...v0.1.1) (2026-12-29)

- Detect PCI graphics and 3D controllers even when Windows has only a basic display driver. Resolve direct AMD, NVIDIA and Intel packages per adapter, including notebook and hybrid systems. Group shared downloads.
- Verify that the intended display adapter has a working replacement driver. Installing a companion audio INF no longer counts as a graphics update.
- Filter current and older ASUS packages against the relevant hardware. Recheck Windows and catalog offers when earlier updates may have changed installed versions.
- Make public Microsoft Update Catalog searches opt-in to avoid long rate-limit pauses on normal scans. Windows Update Agent remains independent.

[Release notes](release-notes/v0.1.1.md)

### [0.1.0](https://github.com/Gorstaks/DriversGet/compare/v0.0.9...v0.1.0) (2026-12-29)

#### Driver discovery

- Search Microsoft Update Catalog for every connected device with a usable hardware ID, including devices already running OEM drivers. Hardware IDs are sent to Microsoft even when Windows Update Agent checks are disabled.
- Prioritize missing drivers and recognize Microsoft basic display, HD audio and Bluetooth drivers. Compare OEM versions against the relevant hardware instead of suppressing a package because another device has the same version.
- Show results during the scan. Retry rate-limited searches, report incomplete scans and reuse successful catalog responses for 15 minutes.
- Report unchanged packages separately and ignore the old install history that included unsuccessful matches. Some manufacturer packages may appear again on the first scan.

#### Downloads and cleanup

- Use **Download listed** during a scan or **Download all** after it finishes to save packages without installing. Windows Update uses its own cache. Catalog storage controller packages are available for manual setup.
- After a successful installation batch, automatically back up and remove unused OEM packages replaced by newer drivers on healthy devices. Skip cleanup after failures or restart requests. Check disconnected devices and verify the exported INF before removal. Removing the old package can prevent one-click rollback.

[Release notes](release-notes/v0.1.0.md)

### [0.0.9](https://github.com/Gorstaks/DriversGet/compare/v0.0.8...v0.0.9) (2026-12-28)

Extended Microsoft Update Catalog searches to devices reporting Code 28, including Intel Dynamic Tuning and PPM components. Excluded storage controller packages from automatic catalog installation.

[Release notes](release-notes/v0.0.9.md)

### [0.0.8](https://github.com/Gorstaks/DriversGet/compare/v0.0.7...v0.0.8) (2026-12-28)

Fixed a crash when menus closed during a click. Updated the styling of menus, Settings, repair tools and confirmation dialogs.

[Release notes](release-notes/v0.0.8.md)

### [0.0.7](https://github.com/Gorstaks/DriversGet/compare/v0.0.6...v0.0.7) (2026-12-28)

Restored Microsoft Update Catalog searches for Realtek devices across motherboard and laptop brands. Added checks for Windows build compatibility.

[Release notes](release-notes/v0.0.7.md)

### [0.0.6](https://github.com/Gorstaks/DriversGet/compare/v0.0.5...v0.0.6) (2026-12-28)

Started comparing manufacturer package titles with installed version numbers to recognize older installations. This could hide updates for unrelated devices with matching version numbers.

[Release notes](release-notes/v0.0.6.md)

### [0.0.5](https://github.com/Gorstaks/DriversGet/compare/v0.0.4...v0.0.5) (2026-12-28)

Recorded manufacturer package identifiers locally to hide previously processed packages on rescan.

[Release notes](release-notes/v0.0.5.md)

### [0.0.4](https://github.com/Gorstaks/DriversGet/compare/v0.0.3...v0.0.4) (2026-12-28)

Moved Wi-Fi and Ethernet updates to the end of the batch and added up to three retries after network interruptions.

[Release notes](release-notes/v0.0.4.md)

### [0.0.3](https://github.com/Gorstaks/DriversGet/compare/v0.0.2...v0.0.3) (2026-12-28)

Switched startup detection to SetupAPI and added the animated scan view, selectable updates and per-package progress. The app requests elevation at launch. Removed the broad public catalog search and Snappy fallback from the main scan.

The release workflow now publishes the executable configuration and its checksum separately for GCenter.

[Release notes](release-notes/v0.0.3.md)

### [0.0.2](https://github.com/Gorstaks/DriversGet/compare/v0.0.1...v0.0.2) (2026-12-28)

Added hardware matching, manufacturer and Microsoft driver searches, checked installation and optional Snappy downloads for missing drivers.

Added repair previews for Visual C++, DirectX, obsolete drivers and display modes. Added release checksums, signing configuration and offline tests.

[Release notes](release-notes/v0.0.2.md)

### [0.0.1](https://github.com/Gorstaks/DriversGet/tree/v0.0.1) (2026-12-13)

Introduced the Windows tray app with direct NVIDIA Game Ready downloads and shortcuts to AMD, Intel and Windows Update. Added automated Windows builds and portable releases.
