; Installs for the current user only, so it needs no administrator. setup.ps1 passes Version, Source and Output, and Development for Canopy Dev.
#ifdef Development
  #define Name "Canopy Dev"
  #define Id "{{56D7DCB1-6EE0-48D7-AC11-10F0A79B4C93}"
  #define Icon "CanopyDev.ico"
#else
  #define Name "Canopy"
  #define Id "{{93454B4E-FFAA-4384-A1DF-B222D1C6D626}"
  #define Icon "Canopy.ico"
#endif

[Setup]
AppId={#Id}
AppName={#Name}
AppVersion={#Version}
AppPublisher=Grove Games
DefaultDirName={autopf}\{#Name}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile={#Icon}
UninstallDisplayIcon={app}\Canopy.exe
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
OutputDir={#Output}
OutputBaseFilename=Canopy-{#Version}-windows-x64-setup

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\Canopy.exe"

[Run]
Filename: "{app}\Canopy.exe"; Description: "{cm:LaunchProgram,{#Name}}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Canopy.exe"; Flags: nowait; Check: IsUpdate

; Canopy passes /UPDATE when it replaces itself.
[Code]
function IsUpdate: Boolean;
begin
  Result := Pos('/UPDATE', Uppercase(GetCmdTail)) > 0;
end;
