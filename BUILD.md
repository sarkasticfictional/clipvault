# Building ClipVault from Source

## Prerequisites
- Windows 10 (build 19041+) or Windows 11 (`x64`)
- .NET 10 SDK (`10.0.x` or later)

## Restore Dependencies
```powershell
dotnet restore ClipVault.sln
```

## Debug Build
```powershell
dotnet build ClipVault.sln -c Debug
```

## Release Build
```powershell
dotnet build ClipVault.sln -c Release
```

## Run Automated Tests
```powershell
dotnet test tests\ClipVault.Tests\ClipVault.Tests.csproj
```

## Run ClipVault Locally
```powershell
dotnet run --project src\ClipVault.App\ClipVault.App.csproj
```

## Generate Standalone Distribution, Portable ZIP, and Windows Installer
```powershell
.\scripts\build-distribution.ps1
```
This outputs a clean, shareable `ClipVault-Distribution/` folder containing:
- `Published/` — Self-contained `win-x64` WinUI 3 + .NET 10 application
- `ClipVault-Portable-win-x64.zip` — Portable ZIP package
- `ClipVault-Setup.exe` — Single-file per-user Windows GUI installer (no admin required)
- `README.md`, `INSTALL.md`, `UNINSTALL.md`, `VERSION.txt`
