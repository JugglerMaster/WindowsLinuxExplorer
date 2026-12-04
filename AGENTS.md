# Agent notes

## Release requirements

Any changes to this project require a new MSI version and a new GitHub release.

Note: the GitHub release is currently v1.0.0 while the project version (`Directory.Build.props` and the MSI) is 0.2.0. Do not ship without reconciling this mismatch.

### Version identity (do not conflate these)

- `Directory.Build.props` — `<Version>` is the .NET/app assembly version.
- `src/WindowsLinuxExplorer.Msi/WindowsLinuxExplorer.wxs` — `<Package Version="0.2.0">` is the MSI `ProductVersion`; this is what WiX reads.
- The GitHub release tag should equal the MSI version (e.g. `v0.2.0`). The v1.0.0 tag is stale (its MSI was 0.1.0) — do not keep a release tagged with a version that does not match the built MSI.

### Install-over-top rule (bad form if skipped)

WiX refuses to install a package whose `ProductVersion` is not greater than the currently installed version. Therefore, every release must **increment** the MSI `Version` (e.g. 0.1.0 -> 0.2.0), matching `Directory.Build.props` and the GitHub release tag — otherwise the installer will not install over the previous release.

1. Bump both `Directory.Build.props` and the wxs `Version` to the new version.
2. Build the MSI (`Create-Installer.ps1`).
3. Commit, then publish the GitHub release with the same version and the new MSI.

Verify the installer build before creating the release.
