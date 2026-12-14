# ClipVault — Local Windows Clipboard Manager

ClipVault is a fast, native, 100% offline Windows 10/11 desktop clipboard manager built with **C#**, **.NET 10**, **WinUI 3 (Windows App SDK 1.7)**, and native Win32 clipboard APIs.

## Key Features
- **100% Local & Private**: Zero cloud hosting, zero accounts, zero telemetry, zero network requests, no SQLite or external database servers. All history and settings are stored locally in `%LOCALAPPDATA%\ClipVault\` using atomic JSON files and local PNG media files.
- **Native Windows 11 Fluent Design**: Mica/Acrylic surfaces, rounded corners, Fluent icons, Dark Mode, Light Mode, and Follow Windows System Theme.
- **Event-Driven Background Monitoring**: Uses native Win32 `AddClipboardFormatListener` (zero polling, low idle CPU). Runs in the Windows System Tray when the main window is closed.
- **Rich Content Support**: Plain text, URLs, code snippets (auto-detects C#, JSON, SQL, Python, JS/TS, PowerShell, HTML/XML, CSS, Shell), HTML clipboard content, copied files, and images with thumbnails.
- **Local Windows OCR**: Extract text offline from copied images using the built-in Windows OCR engine.
- **Floating Quick Widget**: Compact, always-on-top, draggable, resizable quick-access widget that remembers its last position and stays within visible monitor bounds.
- **Global Keyboard Shortcuts**: Defaults to `Alt + Space` for the Floating Widget and `Ctrl + Shift + V` for the Main Window, with automatic Windows conflict detection, clear warnings, and customizable shortcuts in Settings.
- **Snippet Studio**: Create reusable templates (email replies, terminal commands, code templates, links, addresses) with categories, tags, favorites, and optional custom global shortcuts.
- **Storage & Retention Controls**: Unlimited by default, optional automatic expiration (1/7/30/90/180 days or custom), pin protection, image storage limits, Backup/Restore, and Export/Import JSON.

## System Requirements
- Windows 10 (version 2004 / build 19041 or later) or Windows 11, 64-bit (`x64`).
- No administrator privileges required.
- No internet connection required.
- Self-contained distribution includes both the .NET 10 runtime and the Windows App SDK 1.7 runtime.

## Project Structure
```text
ClipVault/
  ClipVault.sln
  src/
    ClipVault.Core/        # Models, local JSON/file storage, classifier, search, OCR, image & startup services
    ClipVault.App/         # WinUI 3 desktop UI, floating widget, native Win32 clipboard, hotkeys & tray
    ClipVault.Installer/   # Native per-user Windows GUI installer & uninstaller (ClipVault-Setup.exe)
  tests/
    ClipVault.Tests/       # Automated xUnit test suite
  installer/
    ClipVault.iss          # Optional Inno Setup 6 script
  scripts/
    build-distribution.ps1 # Automated Release build, test, portable ZIP & installer packager
  ClipVault-Distribution/  # Generated shareable distribution folder (never includes personal data)
```

## Building & Packaging
See [BUILD.md](BUILD.md) for full Debug, Release, and distribution build commands. To generate the complete distribution package automatically:
```powershell
.\scripts\build-distribution.ps1
```
