[Setup]
AppId=SlendyDesktopPreview
AppName=Slendy
AppVersion=0.6.0
VersionInfoVersion=0.6.0.0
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
[Files]
Source: "..\bin\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{group}\Slendy"; Filename: "{app}\Slendy.exe"
Name: "{userdesktop}\Slendy"; Filename: "{app}\Slendy.exe"; Tasks: desktopicon
[Run]
; The list of browsers is written by the program itself, the same way as from its settings.
Filename: "{app}\Slendy.exe"; Parameters: "--register"; Flags: runhidden; Tasks: browser
Filename: "{app}\Slendy.exe"; Description: "{cm:LaunchProgram,Slendy}"; Flags: nowait postinstall skipifsilent
[UninstallRun]
Filename: "{app}\Slendy.exe"; Parameters: "--unregister"; Flags: runhidden; RunOnceId: "SlendyBrowser"
