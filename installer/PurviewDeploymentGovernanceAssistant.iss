; Purview Deployment & Governance Assistant — per-user Windows EXE installer.
; Build with installer/build.ps1. Inno Setup 6.3+ is required; no other package format is produced.
; User data remains in %LOCALAPPDATA%\PurviewGovernanceCopilot and is never removed here.

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

#define MyAppName "Purview Deployment & Governance Assistant"
#define MyAppPublisher "Belle-Raja Corp"
#define MyAppExeName "PurviewGovernanceCopilot.exe"
#define MyAppId "{{7C1B54A9-4E2D-4B7A-9C3E-5D1F8A2B6E40}"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL=https://github.com/rajtechlead/Purview-Setup
AppSupportURL=https://github.com/rajtechlead/Purview-Setup/issues
AppUpdatesURL=https://github.com/rajtechlead/Purview-Setup/releases
DefaultDirName={localappdata}\Programs\Purview Deployment & Governance Assistant
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=Purview-Deployment-Governance-Assistant-Setup
Compression=lzma2/max
SolidCompression=yes
; The EXE, shortcut and setup/uninstall icons all come from the application icon.
SetupIconFile=..\src\PurviewCopilot.UI\Assets\app.ico
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
UsePreviousAppDir=yes
UsePreviousGroup=yes
UsePreviousTasks=yes
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
VersionInfoVersion={#MyAppVersion}
VersionInfoProductName={#MyAppName}
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} installer
VersionInfoCopyright=Copyright (c) {#MyAppPublisher}
SetupLogging=yes
AppMutex=PurviewDeploymentGovernanceAssistant

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,*.xml"

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Comment: "Purview assessment, governance and safe change workspace"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Only the application's own install directory is removed. %LOCALAPPDATA%\PurviewGovernanceCopilot
; (database, settings, logs, backups) is intentionally outside {app} and is preserved on uninstall.
Type: filesandordirs; Name: "{app}"
