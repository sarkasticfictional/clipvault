param(
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
Add-Type -AssemblyName System.IO.Compression.FileSystem

$repoRoot = Split-Path -Parent $PSScriptRoot
$distRoot = Join-Path $repoRoot "ClipVault-Distribution"
$publishedDir = Join-Path $distRoot "Published"
$portableZip = Join-Path $distRoot "ClipVault-Portable-win-x64.zip"
$installerPayloadDir = Join-Path $repoRoot "src\ClipVault.Installer\payload"
$installerPayloadZip = Join-Path $installerPayloadDir "ClipVault-Payload.zip"
$installerOutDir = Join-Path $repoRoot "src\ClipVault.Installer\bin\Publish"

Write-Host "=== ClipVault Distribution Builder ===" -ForegroundColor Cyan

# 1. Clean previous distribution output
if (Test-Path $distRoot) {
    Remove-Item -Recurse -Force $distRoot
}
New-Item -ItemType Directory -Force -Path $publishedDir | Out-Null

# 2. Run tests unless skipped
if (-not $SkipTests) {
    Write-Host "[1/5] Running automated test suite..." -ForegroundColor Yellow
    dotnet test (Join-Path $repoRoot "tests\ClipVault.Tests\ClipVault.Tests.csproj") -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw "Automated tests failed." }
}

# 3. Publish self-contained WinUI 3 + .NET 10 win-x64 application
Write-Host "[2/5] Publishing self-contained ClipVault (win-x64)..." -ForegroundColor Yellow
dotnet publish (Join-Path $repoRoot "src\ClipVault.App\ClipVault.App.csproj") `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:WindowsAppSDKSelfContained=true `
    -p:WindowsPackageType=None `
    -o $publishedDir `
    --no-restore
if ($LASTEXITCODE -ne 0) { throw "ClipVault.App publish failed." }

# Remove debug symbols from distribution to keep package clean
Get-ChildItem -Path $publishedDir -Filter "*.pdb" -Recurse -ErrorAction SilentlyContinue | Remove-Item -Force

# 4. Create Portable ZIP
Write-Host "[3/5] Creating Portable ZIP package..." -ForegroundColor Yellow
if (Test-Path $portableZip) { Remove-Item -Force $portableZip }
[System.IO.Compression.ZipFile]::CreateFromDirectory($publishedDir, $portableZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

# 5. Build single-file native Windows Installer (ClipVault-Setup.exe) with embedded payload
Write-Host "[4/5] Building ClipVault-Setup.exe installer..." -ForegroundColor Yellow
New-Item -ItemType Directory -Force -Path $installerPayloadDir | Out-Null
Copy-Item -Path $portableZip -Destination $installerPayloadZip -Force

dotnet publish (Join-Path $repoRoot "src\ClipVault.Installer\ClipVault.Installer.csproj") `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -o $installerOutDir `
    --no-restore
if ($LASTEXITCODE -ne 0) { throw "ClipVault.Installer publish failed." }

Copy-Item -Path (Join-Path $installerOutDir "ClipVault-Setup.exe") -Destination (Join-Path $distRoot "ClipVault-Setup.exe") -Force
Remove-Item -Recurse -Force $installerPayloadDir

# 5b. Build single-file standalone ClipVault.exe launcher with embedded payload
Write-Host "[4b/5] Building single-file standalone ClipVault.exe..." -ForegroundColor Yellow
$launcherPayloadDir = Join-Path $repoRoot "src\ClipVault.Launcher\payload"
$launcherPayloadZip = Join-Path $launcherPayloadDir "ClipVault-Payload.zip"
$launcherOutDir = Join-Path $repoRoot "src\ClipVault.Launcher\bin\Publish"
New-Item -ItemType Directory -Force -Path $launcherPayloadDir | Out-Null
Copy-Item -Path $portableZip -Destination $launcherPayloadZip -Force

dotnet publish (Join-Path $repoRoot "src\ClipVault.Launcher\ClipVault.Launcher.csproj") `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -o $launcherOutDir `
    --no-restore
if ($LASTEXITCODE -ne 0) { throw "ClipVault.Launcher publish failed." }

Copy-Item -Path (Join-Path $launcherOutDir "ClipVault.exe") -Destination (Join-Path $distRoot "ClipVault.exe") -Force
Copy-Item -Path (Join-Path $launcherOutDir "ClipVault.exe") -Destination (Join-Path $repoRoot "installer\ClipVault.exe") -Force
Remove-Item -Recurse -Force $launcherPayloadDir

# 6. Write distribution documentation & version metadata
Write-Host "[5/5] Writing distribution README, install/uninstall guides, and verifying privacy..." -ForegroundColor Yellow

Copy-Item -Path (Join-Path $repoRoot "README.md") -Destination (Join-Path $distRoot "README.md") -Force

@'
# Installing ClipVault

## Option 1: Windows Installer (Recommended)
1. Double-click **ClipVault-Setup.exe**.
2. Choose your installation folder (defaults to `%LOCALAPPDATA%\Programs\ClipVault` — no administrator privileges required).
3. Optionally enable Start Menu shortcut, Desktop shortcut, and Launch at Windows Startup.
4. Click **Install**.

## Option 2: Portable ZIP
1. Extract **ClipVault-Portable-win-x64.zip** to any folder you like.
2. Run **ClipVault.App.exe**.

## System Requirements
- Windows 10 (version 2004 / build 19041 or later) or Windows 11, 64-bit (x64).
- No internet connection or separate runtime installation required (self-contained .NET 10 + Windows App SDK 1.7).

## Personal Data Location
Each Windows user automatically gets their own private local data directory at:
`%LOCALAPPDATA%\ClipVault\`
'@ | Set-Content -Path (Join-Path $distRoot "INSTALL.md") -Encoding UTF8

@'
# Uninstalling ClipVault

## If Installed via ClipVault-Setup.exe
1. Open **Windows Settings → Apps → Installed apps** (or Control Panel → Programs and Features).
2. Find **ClipVault** and click **Uninstall**.
3. Alternatively, run `%LOCALAPPDATA%\Programs\ClipVault\ClipVault-Uninstall.exe --uninstall`.
4. During uninstall, you will be asked whether to keep or delete your personal clipboard history in `%LOCALAPPDATA%\ClipVault`. By default, your personal history is preserved.

## If Using the Portable ZIP
1. Right-click the ClipVault system tray icon and click **Exit ClipVault**.
2. Delete the extracted ClipVault folder.
3. Optionally delete `%LOCALAPPDATA%\ClipVault` if you also want to remove your saved history and settings.
'@ | Set-Content -Path (Join-Path $distRoot "UNINSTALL.md") -Encoding UTF8

@"
Application: ClipVault
Version: 1.0.0
Target: Windows 10 (19041+) / Windows 11 (win-x64)
Runtime: Self-contained .NET 10 + Windows App SDK 1.7
Build Date (UTC): $([DateTime]::UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'"))
"@ | Set-Content -Path (Join-Path $distRoot "VERSION.txt") -Encoding UTF8

# 7. Privacy verification: ensure ZERO personal history/settings files exist in distribution
$forbidden = Get-ChildItem -Path $distRoot -Recurse -File | Where-Object {
    $_.Name -in @("history.json", "settings.json", "snippets.json") -or $_.Name -like "clipvault-backup-*.json"
}
if ($forbidden.Count -gt 0) {
    throw "Privacy check failed! Found personal data files in ClipVault-Distribution."
}

Write-Host "=== Distribution ready at: $distRoot ===" -ForegroundColor Green
Get-ChildItem $distRoot | Format-Table Name, Length, LastWriteTime -AutoSize
