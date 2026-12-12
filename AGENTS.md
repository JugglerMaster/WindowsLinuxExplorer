# Agent notes

## Release requirements

Any changes to this project require a new MSI version and a new GitHub release.

Note: keep the GitHub release tag equal to the current version. A stale v1.0.0 tag was once out of sync with the 0.2.0 version (it has since been removed); do not ship without reconciling any such mismatch.

### Version identity (do not conflate these)

- `Directory.Build.props` — `<Version>` is the .NET/app assembly version.
- `src/WindowsLinuxExplorer.Msi/WindowsLinuxExplorer.wxs` — `<Package Version="...">` is the MSI `ProductVersion`; this is what WiX reads.
- The GitHub release tag should equal the MSI version (e.g. `v0.3.0`) — do not keep a release tagged with a version that does not match the built MSI.

### Install-over-top rule (bad form if skipped)

WiX refuses to install a package whose `ProductVersion` is not greater than the currently installed version. Therefore, every release must **increment** the MSI `Version` (e.g. 0.1.0 -> 0.2.0), matching `Directory.Build.props` and the GitHub release tag — otherwise the installer will not install over the previous release.

1. Bump both `Directory.Build.props` and the wxs `Version` to the new version.
2. Build the MSI (`Create-Installer.ps1`).
3. Commit, then publish the GitHub release with the same version and the new MSI.

Keep the `MajorUpgrade` element in the wxs (added in 0.3.0): it makes a newer version replace the installed one instead of installing alongside it, and blocks downgrades.

Do NOT pin the `ProductCode`. Windows Installer pins a product's `ProductVersion` to its registered `ProductCode`: installing a bumped version under the same ProductCode fails with error 1638 ("Another version of this product is already installed") — verified empirically going 0.2.2 → 0.3.0 with the old fixed ProductCode `{3817FBD9-C218-4B7F-8A42-7E190FD275CD}`. WiX therefore auto-generates a fresh ProductCode on every build (the wxs/wixproj deliberately omit it), and only the `UpgradeCode` stays constant across versions — it is how FindRelatedProducts locates the old install so RemoveExistingProducts can replace it.

Verify the installer build before creating the release.
