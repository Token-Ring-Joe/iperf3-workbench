; Inno-Setup-Skript für Iperf3Gui (Windows).
; Der Release-Workflow ruft es so auf:
;   iscc /DAppVersion=0.1.0 /DFileVersion=0.1.0-beta /DSourceDir=<publish-Ordner> /DOutputDir=<Ziel> Iperf3Gui.iss
; AppVersion: nur Zahlen (Windows-Dateiversion), FileVersion: vollständige Version für den Dateinamen
; Die feste AppId sorgt dafür, dass ein neues Setup eine vorhandene Installation erkennt,
; in denselben Ordner installiert und sie ersetzt. Die AppId deshalb NIE ändern.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef FileVersion
  #define FileVersion AppVersion
#endif
#ifndef SourceDir
  #define SourceDir "..\..\publish\Iperf3Gui"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\dist"
#endif

#define AppName "iperf3 Workbench"
#define AppExe  "Iperf3Gui.exe"

[Setup]
AppId={{A81B8983-A27D-494B-BF1B-B5BEF930B055}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Token-Ring-Joe
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Ohne Adminrechte für den aktuellen Benutzer installierbar, mit Adminrechten für alle
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
SetupIconFile=..\..\src\Iperf3Gui\Assets\Iperf3Gui.ico
UninstallDisplayIcon={app}\{#AppExe}
LicenseFile=..\..\LICENSE
OutputDir={#OutputDir}
OutputBaseFilename=iperf3-workbench-{#FileVersion}-win-x64-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Läuft die App noch, wird sie vor dem Update geschlossen
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
; Bibliotheken der Vorversion entfernen, damit keine veralteten DLLs liegen bleiben
Type: files; Name: "{app}\*.dll"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
