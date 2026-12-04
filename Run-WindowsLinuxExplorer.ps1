# Builds and launches the Windows Linux Explorer app from the repo root.
# Usage: .\Run-WindowsLinuxExplorer.ps1
$ErrorActionPreference = "Stop"

$root = $PSScriptRoot
if (-not $root) { $root = (Get-Item . -Force).FullName }

$appProject = Join-Path $root "src\WindowsLinuxExplorer.App\WindowsLinuxExplorer.App.csproj"
$binDir = Join-Path $root "src\WindowsLinuxExplorer.App\bin\Debug\net8.0-windows10.0.22621.0\win-x64"
$exe = Join-Path $binDir "WindowsLinuxExplorer.exe"

Write-Host "Building WindowsLinuxExplorer..."
dotnet build $appProject
if ($LASTEXITCODE -ne 0) {
    Write-Error "Build failed."
    exit 1
}

if (-not (Test-Path $exe)) {
    Write-Error "Expected app at $exe but it does not exist."
    exit 1
}

Write-Host "Launching WindowsLinuxExplorer..."
Start-Process -FilePath $exe
