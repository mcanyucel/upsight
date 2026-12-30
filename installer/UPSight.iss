; SPDX-License-Identifier: GPL-3.0-or-later
;
; Inno Setup 6 script. Build it with tools/build-installer.ps1, which publishes the app and the CLI
; first and passes the version from Directory.Build.props.
;
; Installs for the current user only, without administrator rights: the app's settings, history,
; toast ID and start-with-Windows entry are all per user too.

#ifndef AppVersion
  #error AppVersion is not set: build with tools/build-installer.ps1
#endif

#define AppName "UPSight"
#define AppExe "UPSight.App.exe"
#define CliExe "upsight.exe"
#define AppUrl "https://github.com/mcanyucel/upsight"
#define PublishDir "..\artifacts\publish"

[Setup]
; Identifies the app to Windows and to later versions of this installer. Never change it.
AppId={{5070B4D4-AA62-4A19-9582-6055EA05EBA9}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=UPSight contributors
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; The app targets this Windows build (toasts); see UPSight.App.csproj.
MinVersion=10.0.19041
; The mutex of SingleInstance.cs. Setup and uninstall ask the user to quit the app from the tray
; instead of ending it, so its last readings reach the history. An update runs setup silently, where
; that question would cancel it, so the app lets go of the mutex first (SingleInstance.Release).
AppMutex=Local\UPSight
CloseApplications=yes
RestartApplications=no
OutputDir=..\artifacts\installer
OutputBaseFilename=UPSight-{#AppVersion}-win-x64-setup
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
LZMANumBlockThreads=4

[Types]
Name: "app"; Description: "UPSight app"
Name: "full"; Description: "UPSight app and command-line tool"
Name: "custom"; Description: "Custom"; Flags: iscustom

[Components]
Name: "app"; Description: "UPSight app"; Types: app full custom; Flags: fixed
Name: "cli"; Description: "Command-line tool (upsight.exe: probe, watch, dump)"; Types: full

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; Unticking the tool in a later install removes it.
Type: files; Name: "{app}\{#CliExe}"; Components: not cli

[Files]
Source: "{#PublishDir}\App\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs; Components: app
Source: "{#PublishDir}\Cli\{#CliExe}"; DestDir: "{app}"; Flags: ignoreversion; Components: cli
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "{#PublishDir}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; The app writes this key itself (WindowsToastNotifier); the uninstaller only removes it.
Root: HKCU; Subkey: "Software\Classes\AppUserModelId\UPSight"; Flags: dontcreatekey uninsdeletekey

[Run]
; No skipifsilent: a silent install is the app updating itself, and it has to open again afterwards.
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

// The app writes this value (RunKeyStartup). Leave it when it starts a copy in another folder.
procedure RemoveStartWithWindows;
var
  Command: String;
begin
  if RegQueryStringValue(HKCU, RunKey, 'UPSight', Command) and
     (Pos(Lowercase(ExpandConstant('"{app}\{#AppExe}"')), Lowercase(Command)) = 1) then
    RegDeleteValue(HKCU, RunKey, 'UPSight');
end;

// Keeps the data by default, and always in a silent uninstall.
procedure OfferToDeleteData;
var
  LocalData, RoamingData: String;
begin
  LocalData := ExpandConstant('{localappdata}\UPSight');
  RoamingData := ExpandConstant('{userappdata}\UPSight');
  if UninstallSilent or not (DirExists(LocalData) or DirExists(RoamingData)) then
    Exit;

  if MsgBox('Do you also want to delete your UPSight history and settings?' + #13#10#13#10 +
            LocalData + #13#10 + RoamingData + #13#10#13#10 +
            'This cannot be undone. Choose No to keep them for a later install.',
            mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
  begin
    DelTree(LocalData, True, True, True);
    DelTree(RoamingData, True, True, True);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    RemoveStartWithWindows
  else if CurUninstallStep = usPostUninstall then
    OfferToDeleteData;
end;
