; Installs for the current user only, so it needs no administrator. setup.ps1 passes Version, Source and Output.
[Setup]
AppId={{93454B4E-FFAA-4384-A1DF-B222D1C6D626}
AppName=Canopy
AppVersion={#Version}
AppPublisher=Grove Games
DefaultDirName={autopf}\Canopy
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=Canopy.ico
UninstallDisplayIcon={app}\Canopy.exe
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
OutputDir={#Output}
OutputBaseFilename=Canopy-{#Version}-windows-x64-setup

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\Canopy"; Filename: "{app}\Canopy.exe"

[Run]
Filename: "{app}\Canopy.exe"; Description: "{cm:LaunchProgram,Canopy}"; Flags: nowait postinstall skipifsilent
