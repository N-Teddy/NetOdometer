; The Windows setup. Built by packaging/windows.sh, which passes in Name, Exe, Id, Version, Source, Output and OutputName.
; Installs for the current user only, so it never asks for administrator rights and the app can update itself.
#ifndef Compression
  #define Compression "lzma2/max"
#endif

[Setup]
AppId={#Id}
AppName={#Name}
AppVersion={#Version}
AppVerName={#Name} {#Version}
AppPublisher=N-Teddy
AppPublisherURL=https://github.com/N-Teddy/NetOdometer
AppSupportURL=https://github.com/N-Teddy/NetOdometer/issues
VersionInfoVersion={#Version}
DefaultDirName={localappdata}\Programs\{#Name}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
DisableProgramGroupPage=yes
DisableReadyPage=yes
ShowLanguageDialog=yes
WizardStyle=modern dynamic
WizardSmallImageFile=linux\netodometer.png
WizardSmallImageFileDynamicDark=linux\netodometer.png
WizardImageFile=windows-side.png
WizardImageFileDynamicDark=windows-side.png
SetupIconFile=..\src\NetOdometer\Assets\NetOdometer.ico
UninstallDisplayIcon={app}\{#Exe}
UninstallDisplayName={#Name}
; The code below closes the app. Windows' own way would only hide it beside the clock.
CloseApplications=no
Compression={#Compression}
SolidCompression=yes
OutputDir={#Output}
OutputBaseFilename={#OutputName}

[Languages]
Name: en; MessagesFile: "compiler:Default.isl"
Name: fr; MessagesFile: "compiler:Languages\French.isl"
Name: es; MessagesFile: "compiler:Languages\Spanish.isl"

[Messages]
en.SelectLanguageLabel=Choose the language for this setup and for {#Name}.
fr.SelectLanguageLabel=Choisissez la langue de l'installation et de {#Name}.
es.SelectLanguageLabel=Elija el idioma de la instalación y de {#Name}.

[CustomMessages]
en.DeleteHistory=Also delete your usage history?%n%nChoose No if you may install {#Name} again.
fr.DeleteHistory=Supprimer aussi votre historique d'utilisation ?%n%nChoisissez Non si vous pensez réinstaller {#Name}.
es.DeleteHistory=¿Eliminar también su historial de uso?%n%nElija No si piensa volver a instalar {#Name}.

[Tasks]
Name: desktopicon; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\{#Exe}"
Name: "{autodesktop}\{#Name}"; Filename: "{app}\{#Exe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#Exe}"; Description: "{cm:LaunchProgram,{#Name}}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\{#Exe}"; Flags: nowait; Check: IsUpdate

[UninstallDelete]
Type: files; Name: "{app}\language.txt"
Type: filesandordirs; Name: "{app}\update-files"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  ApprovedKey = 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run';
  ModifyState = 2;

var
  Installed: Boolean;

function OpenEvent(Access: Cardinal; Inherit: BOOL; Name: String): THandle; external 'OpenEventW@kernel32.dll stdcall';
function SetEvent(Event: THandle): BOOL; external 'SetEvent@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): BOOL; external 'CloseHandle@kernel32.dll stdcall';

{ Started by the app's own Update button. }
function IsUpdate: Boolean;
begin
  Result := ExpandConstant('{param:update|no}') = 'yes';
end;

function IsRunning: Boolean;
begin
  Result := CheckForMutexes('Local\{#Name}');
end;

{ Ends the app, from whichever folder it runs. Versions up to 1.1.1 can't be asked, so they are stopped. Nothing is
  lost: Windows keeps the usage records, and the history file survives a sudden end. }
procedure CloseApp;
var
  Event: THandle;
  Tries, Code: Integer;
begin
  if not IsRunning then Exit;
  Log('The app is running.');
  Event := OpenEvent(ModifyState, False, 'Local\{#Name}.Quit');
  if Event <> 0 then
  begin
    SetEvent(Event);
    CloseHandle(Event);
    for Tries := 1 to 50 do
      if IsRunning then Sleep(200);
  end;
  if IsRunning then
  begin
    Log('It has to be stopped.');
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#Exe}', '', SW_HIDE, ewWaitUntilTerminated, Code);
    for Tries := 1 to 25 do
      if IsRunning then Sleep(200);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseApp;
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep <> ssPostInstall then Exit;
  Installed := True;
  { The app starts in this language, until another is chosen in its Settings. }
  SaveStringToFile(ExpandConstant('{app}\language.txt'), ActiveLanguage, False);
end;

{ If an update didn't work out, the version that was there comes back. }
procedure DeinitializeSetup;
var
  App: String;
  Code: Integer;
begin
  if Installed or not IsUpdate then Exit;
  App := ExpandConstant('{param:dir|}') + '\{#Exe}';
  if FileExists(App) then Exec(App, '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Entry, History: String;
begin
  if Step = usUninstall then
  begin
    CloseApp;
    { Only if it starts this copy, not one in another folder }
    if RegQueryStringValue(HKCU, RunKey, '{#Name}', Entry) and (Pos(Lowercase(ExpandConstant('{app}\')), Lowercase(Entry)) > 0) then
    begin
      RegDeleteValue(HKCU, RunKey, '{#Name}');
      RegDeleteValue(HKCU, ApprovedKey, '{#Name}');
    end;
  end;
  if Step = usPostUninstall then
  begin
    History := ExpandConstant('{localappdata}\{#Name}');
    if DirExists(History) and (SuppressibleMsgBox(CustomMessage('DeleteHistory'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES) then
      DelTree(History, True, True, True);
  end;
end;
