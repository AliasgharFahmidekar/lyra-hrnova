#define MyAppName "Lyra HR"
#define MyAppVersion "0.1.0"
#define MyAppPublisher "Lyra"
#define MyAppExeName "LyraHR.exe"

[Setup]
AppId={{A1B2C3D4-E5F6-47A8-9B10-112131415161}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\Lyra HR
DefaultGroupName=Lyra HR
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\artifacts\installer
OutputBaseFilename=LyraHR-Setup-{#MyAppVersion}-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}
ArchitecturesInstallIn64BitMode=x64
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Lyra HR"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\Lyra HR"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch Lyra HR"; Flags: postinstall nowait skipifsilent

[UninstallDelete]
; Deliberately keep %LOCALAPPDATA%\LyraHR so the user's database survives uninstall.
