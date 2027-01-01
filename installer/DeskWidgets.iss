; The one file people download: DeskWidgets-Setup.exe, made with Inno Setup 6.7 (https://jrsoftware.org/isinfo.php).
;   dotnet publish src\DeskWidgets -c Release -r win-x64 --self-contained true -o dist\win-x64\app
;   ISCC.exe /DVersion=1.2.3 installer\DeskWidgets.iss        writes dist\DeskWidgets-Setup.exe
;
; Installs for the current user, without administrator rights, into the folder that the earlier zips used
; (%LOCALAPPDATA%\DeskWidgets), so an update keeps the settings. Only the "app" folder in it is replaced.
; With /DIR=folder it makes a separate copy for trying out: no Start menu or sign-in entry, and not in the list of apps.

#ifndef Version
  #define Version "0.0.0"
#endif
#define Dash Pos("-", Version)
#define Exe "{app}\app\DeskWidgets.exe"
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"

[Setup]
AppId=DeskWidgets
AppName=DeskWidgets
AppVersion={#Version}
AppVerName=DeskWidgets {#Version}
AppPublisher=DeskWidgets contributors
AppPublisherURL=https://github.com/ofirgrinstein/deskwidgets
VersionInfoVersion={#Dash ? Copy(Version, 1, Dash - 1) : Version}
PrivilegesRequired=lowest
MinVersion=10.0.19041
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; The app looks for its settings in this folder, so there is nothing to choose.
DefaultDirName={localappdata}\DeskWidgets
UsePreviousAppDir=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
UsePreviousTasks=no
UninstallFilesDir={app}\uninstall
UninstallDisplayName=DeskWidgets
UninstallDisplayIcon={#Exe}
CreateUninstallRegKey=IsUsualFolder
RestartApplications=no
ShowLanguageDialog=no
; English unless /LANG says otherwise, like the app itself. An update keeps the language of the earlier installation.
LanguageDetectionMethod=none
WizardStyle=modern dynamic
WizardImageFile=side.png
WizardSmallImageFile=logo.png
SetupIconFile=..\src\DeskWidgets\app.ico
Compression=lzma2/max
SolidCompression=yes
OutputDir=..\dist
OutputBaseFilename=DeskWidgets-Setup

[Languages]
Name: en; MessagesFile: compiler:Default.isl
Name: he; MessagesFile: compiler:Languages\Hebrew.isl

[Messages]
; The first page is the only one before installing, so it says what will happen instead of "Select Additional Tasks".
en.WizardSelectTasks=Install DeskWidgets
he.WizardSelectTasks=התקנת DeskWidgets
en.SelectTasksDesc=Only for you, without administrator rights
he.SelectTasksDesc=רק למשתמש שלך, בלי הרשאות מנהל
en.SelectTasksLabel2=Click Install to begin. If DeskWidgets is already installed, it is updated and your settings are kept.
he.SelectTasksLabel2=לוחצים על "התקן" כדי להתחיל. אם התוכנה כבר מותקנת היא תתעדכן, וההגדרות יישמרו.
en.FinishedHeadingLabel=DeskWidgets is installed
he.FinishedHeadingLabel=ההתקנה הסתיימה
en.FinishedLabel=Everything you need later is in the purple DeskWidgets icon near the Windows clock.
he.FinishedLabel=כל מה שצריך בהמשך נמצא בסמל הסגול של DeskWidgets, ליד השעון של Windows.

[CustomMessages]
en.Autostart=Start DeskWidgets when I sign in to Windows
he.Autostart=להפעיל את DeskWidgets בכל כניסה ל-Windows
en.StillRunning=DeskWidgets is still running and could not be closed. Close it from its icon near the Windows clock, then try again.
he.StillRunning=התוכנה DeskWidgets עדיין פועלת ולא הצלחנו לסגור אותה. סוגרים אותה מהסמל שליד השעון של Windows ומנסים שוב.
en.DeleteData=Also delete your settings, connected links, tasks and notes?%n%nChoose No to keep them for the next time you install DeskWidgets.
he.DeleteData=למחוק גם את ההגדרות, הקישורים שחוברו, המטלות והפתקים?%n%nבחירה ב"לא" תשמור אותם להתקנה הבאה.

[Tasks]
Name: autostart; Description: {cm:Autostart}; Check: IsUsualFolder

[InstallDelete]
; Files that the new version no longer has, and the helpers of the earlier zips, which Windows' own list of apps replaces.
Type: filesandordirs; Name: "{app}\app"
Type: files; Name: "{app}\start.cmd"
Type: files; Name: "{app}\stop.cmd"
Type: files; Name: "{app}\uninstall.cmd"

[Files]
Source: "..\dist\win-x64\app\*"; DestDir: "{app}\app"; Flags: ignoreversion recursesubdirs
Source: "..\LICENSE"; DestDir: "{app}\app"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\DeskWidgets"; Filename: "{#Exe}"; Check: IsUsualFolder

[Registry]
Root: HKCU; Subkey: "{#RunKey}"; ValueType: string; ValueName: "DeskWidgets"; ValueData: """{#Exe}"""; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "{#Exe}"; Description: "{cm:LaunchProgram,DeskWidgets}"; Flags: nowait postinstall skipifsilent
Filename: "{#Exe}"; Flags: nowait; Check: ReopenAfterSilentUpdate

[UninstallRun]
Filename: "{#Exe}"; Parameters: "--stop"; RunOnceId: "stop"; Flags: runhidden

[Code]
var
  WasRunning, TasksPrepared, DeleteData: Boolean;

function IsUsualFolder: Boolean;
begin
  Result := ExpandConstant('{param:DIR|}') = '';
end;

function IsRunning: Boolean;
begin
  Result := FindWindowByWindowName('DeskWidgetsController') <> 0;
end;

function ReopenAfterSilentUpdate: Boolean;
begin
  Result := WizardSilent and WasRunning;
end;

{ An update keeps the choice about starting at sign-in, also one that was made with install.cmd. }
procedure CurPageChanged(CurPageID: Integer);
var
  Entry: String;
begin
  if CurPageID <> wpSelectTasks then Exit;
  WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
  if TasksPrepared then Exit;
  TasksPrepared := True;
  if (ExpandConstant('{param:TASKS|-}{param:MERGETASKS|-}') = '--') and FileExists(ExpandConstant('{#Exe}'))
    and not RegQueryStringValue(HKCU, '{#RunKey}', 'DeskWidgets', Entry) then
    WizardSelectTasks('!autostart');
end;

{ The files of a running copy are locked. --stop returns once it has really ended, or 2 when it did not. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  WasRunning := IsRunning;
  if FileExists(ExpandConstant('{#Exe}')) and Exec(ExpandConstant('{#Exe}'), '--stop', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 2) then
    Result := CustomMessage('StillRunning');
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if CurStep <> ssPostInstall then Exit;
  if IsUsualFolder and not WizardIsTaskSelected('autostart') then
    RegDeleteValue(HKCU, '{#RunKey}', 'DeskWidgets');
  { A copy in another folder: only one runs at a time, and the new one would close at once. }
  if IsRunning then
    Exec(ExpandConstant('{#Exe}'), '--stop', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

{ Settings stay unless the person says otherwise. /DELETEDATA=1 answers yes in a silent removal. }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    DeleteData := (ExpandConstant('{param:DELETEDATA|-}') <> '-')
      or (SuppressibleMsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES);
  if (CurUninstallStep = usPostUninstall) and DeleteData then
    DelTree(ExpandConstant('{app}'), True, True, True);
end;
