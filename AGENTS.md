# Agent notes

## Release requirements

Any changes to this project require a new MSI version and a new GitHub release.

Note: the GitHub release is currently 1.0 while the project version (`Directory.Build.props` and the MSI) is 0.2.0. Do not ship without reconciling this mismatch.

Do not ship or describe a change as "done" without:

1. Bumping the MSI version (see `Create-Installer.ps1` and `Directory.Build.props`).
2. Building the installer.
3. Publishing a GitHub release for the new version.

Verify the installer build before creating the release.
