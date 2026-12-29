# Code signing policy

**Preparation only.** DriversGet has not been approved by SignPath Foundation. Existing releases are unchanged. Only claim Foundation signing after verifying a specific release.

The proposed publisher credit after acceptance is “Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org/)”.

## Scope and responsibility

The proposed author, reviewer of outside contributions and release approver is the repository owner [Gorstaks](https://github.com/Gorstaks). Confirm these roles and enforce MFA for all project members on GitHub and SignPath before applying. Review all outside contributions, build scripts and workflow changes. A trusted approver must inspect the exact commit, build provenance and signing request for each release.

The only proposed target is **DriversGet.exe** (product DriversGet, version 0.1.1.0) built by [the Windows workflow](.github/workflows/signpath.yml). Do not submit third-party binaries, existing releases or local builds. Confirm source ownership, dependency licenses and the [Foundation conditions](https://signpath.org/terms) before requesting access.

## Privacy and system changes

NVIDIA driver checks can send hardware and OS selection details to [NVIDIA](https://www.nvidia.com/en-us/about-nvidia/privacy-policy/). Vendor links open third-party sites, including AMD, Intel and Microsoft. They receive normal browser request metadata. Review scheduling and download settings before enabling periodic checks.

Hardware scans use local Windows device information. Manufacturer lookups may send product names and Windows versions to vendors. Public Microsoft Update Catalog searches are off by default. Enabling them sends hardware IDs for connected devices, including devices with working drivers, and selected model-specific compatible IDs. These requests are independent of the Windows Update Agent setting. The app keeps successful catalog results in memory for 15 minutes. Local logs may contain device IDs and download paths. Automatic cleanup stores verified backups under the local DriversGet DriverBackups folder. Optional Snappy acquisition uses BitTorrent, which exposes the connection IP address to peers and may upload data. DriversGet downloads checksum-pinned archive and torrent tools on demand.

Driver installation, runtime setup and cleanup require explicit action. The repair preview is read-only. Applying selected repairs can install Microsoft runtimes, remove backed-up driver packages or change the display mode. See the [repair guide](README.md#gaming-and-repair).

## Removal

Exit the tray app and delete DriversGet.exe and its configuration. Installed drivers and runtimes remain under Windows management. Review downloaded files and settings in %APPDATA%\DriversGet. Keep any needed driver backups in %LOCALAPPDATA%\DriversGet\DriverBackups.

## Maintainer checklist

1. Review the [license](LICENSE), release disclosures, dependencies, permissions and privacy notices. Resolve any missing consent or uninstallation steps. Apply at [SignPath Foundation](https://signpath.org/apply) with this repository, its downloads and this policy.
2. After approval, connect only this repository to the SignPath GitHub App. Require verified GitHub Actions origin for this repository, main branch and workflow. Import [artifact.xml](.github/signpath/artifact.xml) as a ZIP configuration. Review the exact product, file and version with each version bump and update both the workflow and server-side configuration. Require manual approval in SignPath.
3. Create a GitHub environment named **signpath-production** restricted to main with required reviewers. Store a submitter-only token in its secret **SIGNPATH_API_TOKEN**. Set **SIGNPATH_ORGANIZATION_ID**, **SIGNPATH_PROJECT_SLUG**, **SIGNPATH_SIGNING_POLICY_SLUG** and **SIGNPATH_ARTIFACT_CONFIGURATION_SLUG** as environment variables in GitHub Actions settings. Set the repository variable **SIGNPATH_APPROVED** to **true** only after approval and configuration.
4. Run [SignPath preparation](https://github.com/Gorstaks/DriversGet/actions/workflows/signpath.yml) on main without submission first. Confirm the unsigned artifact and commit. Then dispatch with submission checked and approve the request after review. The signing job has no checkout and cannot publish releases.
5. Verify the signed artifact, timestamp and product version independently. Include a [Code signing policy](https://github.com/Gorstaks/DriversGet/blob/main/SIGNING.md) link on download pages and in release notes. Coordinate the release before tagging to avoid publishing unsigned output through an existing release workflow. Never silently replace a previously published file.

Report suspected signing misuse privately through [SignPath Foundation](https://signpath.org/terms) and the project maintainer. Suspend signing while any report is investigated.
