# Builds the WindowsLinuxExplorer MSI installer and places it in artifacts/.
# Usage: .\Create-Installer.ps1
$ErrorActionPreference = "Stop"

$root = $PSScriptRoot
if (-not $root) { $root = (Get-Item . -Force).FullName }

$appProject = Join-Path $root "src\WindowsLinuxExplorer.App\WindowsLinuxExplorer.App.csproj"
$appDirectory = Join-Path $root "src\WindowsLinuxExplorer.App"
$binDir = Join-Path $appDirectory "bin\Release\net8.0-windows10.0.22621.0\win-x64\publish"
$exe = Join-Path $binDir "WindowsLinuxExplorer.exe"
$icon = Join-Path $binDir "Assets\app.ico"

Write-Host "Publishing Windows Linux Explorer (release, win-x64)..."
dotnet publish $appProject -c Release
if ($LASTEXITCODE -ne 0) {
    Write-Error "Publish failed."
    exit 1
}

foreach ($missing in @($exe, $icon)) {
    if (-not (Test-Path $missing)) {
        Write-Error "Expected $missing in the publish output but it was not found."
        exit 1
    }
}

Write-Host "Building the MSI installer..."
$msiProject = Join-Path $root "src\WindowsLinuxExplorer.Msi\WindowsLinuxExplorer.wixproj"
dotnet build $msiProject -c Release --no-restore -t:Rebuild
if ($LASTEXITCODE -ne 0) {
    Write-Error "MSI build failed."
    exit 1
}

$output = Join-Path $root "artifacts\WindowsLinuxExplorer.msi"
if (-not (Test-Path $output)) {
    Write-Error "Expected installer at $output but it does not exist."
    exit 1
}

Write-Host ""
Write-Host "Installer ready: $output"
