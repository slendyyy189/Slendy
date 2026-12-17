[Setup]
AppId=SlendyDesktopPreview
AppName=Slendy
AppVersion=0.6.3
VersionInfoVersion=0.6.3.0
CloseApplications=yes
RestartApplications=no
ChangesAssociations=yes
DefaultDirName={localappdata}\Programs\Slendy
DefaultGroupName=Slendy
DisableDirPage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\..
OutputBaseFilename=Slendy-Setup
SetupIconFile=..\assets\Slendy.ico
UninstallDisplayIcon={app}\Slendy.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
MinVersion=10.0
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
[Tasks]
Name: desktopicon; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked
Name: browser; Description: "{cm:Browser}"; Flags: unchecked
[CustomMessages]
english.Browser=List Slendy among the browsers of Windows (you choose the default one yourself)
russian.Browser=Добавить Slendy в список браузеров Windows (браузер по умолчанию вы выбираете сами)
german.Browser=Slendy in die Browserliste von Windows aufnehmen (den Standard wählen Sie selbst)
english.CloseMain=Close the Main profile in Slendy, then retry to back it up.
russian.CloseMain=Закройте основной профиль Slendy и повторите попытку, чтобы сохранить резервную копию.
german.CloseMain=Schließen Sie das Hauptprofil in Slendy und versuchen Sie die Sicherung erneut.
english.BackupFailed=Could not back up the Main profile to
russian.BackupFailed=Не удалось сохранить копию основного профиля в
german.BackupFailed=Das Hauptprofil konnte nicht gesichert werden in
[Files]
Source: "..\bin\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{group}\Slendy"; Filename: "{app}\Slendy.exe"
Name: "{userdesktop}\Slendy"; Filename: "{app}\Slendy.exe"; Tasks: desktopicon
[Run]
; The list of browsers is written by the program itself, the same way as from its settings.
Filename: "{app}\Slendy.exe"; Parameters: "--register"; Flags: runhidden; Tasks: browser
Filename: "{app}\Slendy.exe"; Description: "{cm:LaunchProgram,Slendy}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Slendy.exe"; Parameters: "--profile={code:UpdateProfile}"; Flags: nowait; Check: IsUpdate
[UninstallRun]
Filename: "{app}\Slendy.exe"; Parameters: "--unregister"; Flags: runhidden; RunOnceId: "SlendyBrowser"

[Code]
function UpdateProfile(Param: String): String;
var
  I: Integer;
begin
  Result := ExpandConstant('{param:SLENDYUPDATE|}');
  if Length(Result) > 32 then Result := '';
  for I := 1 to Length(Result) do
    if not (((Result[I] >= '0') and (Result[I] <= '9')) or
            ((Result[I] >= 'A') and (Result[I] <= 'Z')) or
            ((Result[I] >= 'a') and (Result[I] <= 'z')) or
            (Ord(Result[I]) > 127)) then begin
      Result := '';
      Exit;
    end;
end;

function IsUpdate: Boolean;
begin
  Result := WizardSilent and (UpdateProfile('') <> '');
end;

function BackupProfile(Profile: String): String;
var
  Source, Backup: String;
  Code: Integer;
begin
  Result := '';
  Source := ExpandConstant('{localappdata}\Slendy\Profiles\') + Profile;
  if not DirExists(Source) then Exit;
  if CheckForMutexes('Local\Slendy-' + Uppercase(Profile)) then begin
    Result := CustomMessage('CloseMain');
    Exit;
  end;
  Backup := ExpandConstant('{localappdata}\Slendy\Backups\') + Profile + '-before-{#SetupSetting("AppVersion")}-'
    + GetDateTimeString('yyyymmdd-hhnnsszzz', '-', ':');
  if DirExists(Backup) or not Exec(ExpandConstant('{sys}\robocopy.exe'),
    '"' + Source + '" "' + Backup + '" /E /XJ /COPY:DAT /DCOPY:T /R:1 /W:1',
    '', SW_HIDE, ewWaitUntilTerminated, Code) then begin
    Result := CustomMessage('BackupFailed') + ' ' + Backup;
    Exit;
  end;
  if (Code <> 0) and (Code <> 1) then
    Result := CustomMessage('BackupFailed') + ' ' + Backup
  else if CheckForMutexes('Local\Slendy-' + Uppercase(Profile)) then
    Result := CustomMessage('CloseMain');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  I: Integer;
  Profile: String;
begin
  Profile := UpdateProfile('');
  if IsUpdate then begin
    for I := 1 to 200 do begin
      if not CheckForMutexes('Local\Slendy-' + Uppercase(Profile)) then Break;
      Sleep(100);
    end;
    if CheckForMutexes('Local\Slendy-' + Uppercase(Profile)) then begin
      Result := CustomMessage('CloseMain');
      Exit;
    end;
  end;
  Result := BackupProfile('Main');
  if (Result = '') and IsUpdate and (Uppercase(Profile) <> 'MAIN') then
    Result := BackupProfile(Profile);
end;
