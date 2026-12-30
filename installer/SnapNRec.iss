; Установщик SnapNRec (Inno Setup 6)
; Сборка: "C:\Program Files(x86)\Inno Setup 6\ISCC.exe" installer\SnapNRec.iss

#define MyAppName "SnapNRec"
#define MyAppVersion "1.0.3"
#define MyAppExeName "SnapNRec.exe"
#ifndef MySourceDir
#define MySourceDir "..\bin\Release\net48"
#endif

[Setup]
AppId={{B4E7A9C2-3F58-4D61-9A0E-6C7B1D2F8E45}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog commandline
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=SnapNRec-{#MyAppVersion}-setup
SetupIconFile=..\app.ico
LicenseFile=license.txt
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
VersionInfoVersion=1.0.3.0
VersionInfoProductName={#MyAppName}
VersionInfoDescription=SnapNRec {#MyAppVersion} Setup

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#MySourceDir}\*"; Excludes: "*.pdb,*.lnk,*.xml"; DestDir: "{app}"; Flags: ignoreversion
Source: "license.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
