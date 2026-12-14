; Optional Inno Setup 6 script for ClipVault (per-user, no admin required)
[Setup]
AppName=ClipVault
AppVersion=1.0.0
AppPublisher=ClipVault
DefaultDirName={localappdata}\Programs\ClipVault
DefaultGroupName=ClipVault
PrivilegesRequired=lowest
OutputDir=..\ClipVault-Distribution
OutputBaseFilename=ClipVault-InnoSetup-1.0.0
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\ClipVault.App\Assets\ClipVault.ico
UninstallDisplayIcon={app}\ClipVault.App.exe

[Tasks]
Name: "desktopicon"; Description: "Create a Desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked
Name: "startup"; Description: "Launch ClipVault at Windows startup"; GroupDescription: "Startup:"; Flags: unchecked

[Files]
Source: "..\ClipVault-Distribution\Published\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\ClipVault"; Filename: "{app}\ClipVault.App.exe"
Name: "{autodesktop}\ClipVault"; Filename: "{app}\ClipVault.App.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "ClipVault"; ValueData: """{app}\ClipVault.App.exe"" --minimized"; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\ClipVault.App.exe"; Description: "Launch ClipVault"; Flags: nowait postinstall skipifsilent

; Personal history in %LOCALAPPDATA%\ClipVault is intentionally preserved on uninstall unless the user deletes it manually.
