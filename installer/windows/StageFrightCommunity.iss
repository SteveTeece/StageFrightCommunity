; Inno Setup script for the StageFright Community Windows installer.
;
; Built by .github/workflows/beta-pre-release.yml, which publishes the app unpackaged and
; self-contained (WindowsPackageType=None, SelfContained=true, WindowsAppSDKSelfContained=true)
; and then compiles this script with ISCC.exe, passing the defines below on the command line:
;
;   ISCC.exe /DSourceDir=<publish folder> /DOutputDir=<folder> /DOutputBaseName=<file name>
;            /DAppVersion=1.0.0-beta.1 /DAppNumericVersion=1.0.0.1 StageFrightCommunity.iss
;
; The app keeps its database, logs and plugins in the user's app-data folder, never in the
; install folder, so uninstalling removes the program but leaves the user's data in place.

#ifndef SourceDir
  #error SourceDir must be defined: the folder holding the published StageFright.App.exe
#endif
#ifndef AppVersion
  #define AppVersion "0.0.0-dev"
#endif
#ifndef AppNumericVersion
  #define AppNumericVersion "0.0.0.0"
#endif
#ifndef OutputDir
  #define OutputDir "."
#endif
#ifndef OutputBaseName
  #define OutputBaseName "StageFrightCommunity-setup"
#endif

#define AppName "StageFright Community"
#define AppExeName "StageFright.App.exe"

[Setup]
; AppId identifies the app to Windows across versions, so a newer installer upgrades an older
; install in place. Never change it.
AppId={{CE4A8E31-4A26-498C-9F77-015F2355476B}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppName}
VersionInfoVersion={#AppNumericVersion}
VersionInfoProductTextVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Installs for the current user without admin rights by default; the user can choose an
; all-users install (which asks for admin rights) on the first page.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir={#OutputDir}
OutputBaseFilename={#OutputBaseName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=auto
CloseApplications=yes
UninstallDisplayIcon={app}\{#AppExeName}
UninstallDisplayName={#AppName}

[Languages]
; The languages the app itself ships, where Inno Setup has an official translation.
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "polish"; MessagesFile: "compiler:Languages\Polish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
