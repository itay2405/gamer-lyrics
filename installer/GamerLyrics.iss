; The setup wizard: a front end for install.ps1 (the same script as the PowerShell one-liner), built by build.ps1.
; Per-user, no admin rights: Spicetify refuses to run elevated.
#ifndef Version
  #error Run build.ps1 (it passes /DVersion=...)
#endif

[Setup]
AppId=GamerLyrics
AppName=Gamer Lyrics
AppVersion={#Version}
AppVerName=Gamer Lyrics {#Version}
AppPublisher=itay2405
AppPublisherURL=https://github.com/itay2405/gamer-lyrics
AppSupportURL=https://github.com/itay2405/gamer-lyrics#-troubleshooting
VersionInfoVersion={#Version}
DefaultDirName={localappdata}\GamerLyrics
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=no
AlwaysShowDirOnReadyPage=no
PrivilegesRequired=lowest
MinVersion=10.0
CloseApplications=no
SetupLogging=yes
OutputDir=..\dist
OutputBaseFilename=GamerLyricsSetup
SetupIconFile=..\assets\icon.ico
UninstallDisplayIcon={app}\GamerLyrics.exe
UninstallDisplayName=Gamer Lyrics
WizardStyle=modern dark
WizardImageFile=wizard.bmp
WizardSmallImageFile=wizard-small.bmp
Compression=lzma2
SolidCompression=yes

[Messages]
WelcomeLabel1=Sing along without leaving the game
WelcomeLabel2=Gamer Lyrics shows the lyrics of your Spotify song as a faint overlay on top of your games.%n%nSetup also installs what it needs if it's missing: Spotify, Spicetify and Spicy Lyrics.%n%nSpotify restarts during setup, so your music will pause.
FinishedHeadingLabel=You're all set
FinishedLabelNoIcons=Play a song in Spotify and the lyrics fade in.%n%nIf Spotify shows a Spicy Lyrics window, click "Approve and continue" there. That turns on word-by-word timing.%n%nCtrl+Alt+L shows or hides the lyrics. Double-click the icon next to the clock for settings.
FinishedLabel=Play a song in Spotify and the lyrics fade in.%n%nIf Spotify shows a Spicy Lyrics window, click "Approve and continue" there. That turns on word-by-word timing.%n%nCtrl+Alt+L shows or hides the lyrics. Double-click the icon next to the clock for settings.
WizardSelectTasks=Options
SelectTasksDesc=
SelectTasksLabel2=You can change these later.
WizardReady=Ready to install
ReadyLabel1=
ReadyLabel2a=Click Install to start.
ClickFinish=Games need to run in borderless or windowed mode.

[Tasks]
Name: autostart; Description: "Start Gamer Lyrics with Windows"
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\dist\GamerLyrics.zip"; Flags: dontcopy
Source: "..\install.ps1"; Flags: dontcopy
Source: "..\uninstall.ps1"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userdesktop}\Gamer Lyrics"; Filename: "{app}\GamerLyrics.exe"; Tasks: desktopicon

[UninstallRun]
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command ""$env:GAMERLYRICS_WIZARD=1; & '{app}\uninstall.ps1'"""; Flags: runhidden waituntilterminated; RunOnceId: "GamerLyrics"

[UninstallDelete]
Type: dirifempty; Name: "{app}"

[Code]
var
  Progress: TOutputMarqueeProgressWizardPage;
  Problem: String;
  ReplaceStore: Boolean;

function InitializeSetup: Boolean;
begin
  Result := not IsAdmin;
  if not Result then
    SuppressibleMsgBox('Setup is running as administrator, and Spicetify won''t work that way.' + #13#10#13#10 +
      'Start Setup with a normal double-click, not "Run as administrator".', mbError, MB_OK, IDOK);
end;

procedure InitializeWizard;
begin
  Progress := CreateOutputMarqueeProgressPage('Setting things up', 'This takes a minute or two. Spotify will restart.');
end;

function HasSpotify: Boolean;
begin
  Result := FileExists(ExpandConstant('{userappdata}\Spotify\Spotify.exe'));
end;

function HasStoreSpotify: Boolean;
begin
  Result := not HasSpotify and DirExists(ExpandConstant('{localappdata}\Packages\SpotifyAB.SpotifyMusic_zpdnekdrzrea0'));
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfo, MemoDir, MemoType, MemoComponents, MemoGroup, MemoTasks: String): String;
begin
  Result := 'Setup will:' + NewLine;
  if HasStoreSpotify then Result := Result + Space + 'Replace the Microsoft Store Spotify with the desktop version' + NewLine
  else if not HasSpotify then Result := Result + Space + 'Install Spotify (from spotify.com)' + NewLine;
  if FileExists(ExpandConstant('{localappdata}\spicetify\spicetify.exe')) then Result := Result + Space + 'Update Spicetify' + NewLine
  else Result := Result + Space + 'Install Spicetify (lets extensions run in Spotify)' + NewLine;
  Result := Result + Space + 'Add Gamer Lyrics and Spicy Lyrics to Spotify, and restart it' + NewLine;
  if MemoTasks <> '' then Result := Result + NewLine + MemoTasks;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpReady) and HasStoreSpotify then begin
    ReplaceStore := SuppressibleMsgBox('You have the Microsoft Store version of Spotify, which can''t run extensions.' + #13#10#13#10 +
      'Replace it with the desktop version? You''ll sign in to Spotify again. Your playlists are safe.', mbConfirmation, MB_YESNO, IDNO) = IDYES;
    Result := ReplaceStore;
  end;
end;

procedure OnOutput(const S: String; const Error, FirstLine: Boolean);
var
  Line: String;
begin
  Line := Trim(S);
  if Copy(Line, 1, 3) = '>  ' then Progress.SetText(Copy(Line, 4, 200) + '...', '');
  if Copy(Line, 1, 3) = 'X  ' then Problem := Copy(Line, 4, 500);
  Progress.Animate;
end;

function Quoted(const S: String): String;  // for a '...' string in PowerShell
begin
  Result := S;
  StringChangeEx(Result, '''', '''''', True);
  Result := '''' + Result + '''';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Cmd: String;
  Code: Integer;
begin
  Problem := '';
  ExtractTemporaryFile('GamerLyrics.zip');
  ExtractTemporaryFile('install.ps1');
  Cmd := '$env:GAMERLYRICS_ZIP=' + Quoted(ExpandConstant('{tmp}\GamerLyrics.zip')) + '; ';
  if ReplaceStore then Cmd := Cmd + '$env:GAMERLYRICS_REPLACE_STORE=1; ';
  if not WizardIsTaskSelected('autostart') then Cmd := Cmd + '$env:GAMERLYRICS_NOAUTOSTART=1; ';
  Cmd := Cmd + '& ' + Quoted(ExpandConstant('{tmp}\install.ps1'));
  Progress.SetText('Getting ready...', '');
  Progress.Show;
  try
    if not ExecAndLogOutput(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      '-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "' + Cmd + '"', '', SW_HIDE, ewWaitUntilTerminated, Code, @OnOutput) then
      Problem := 'Windows PowerShell didn''t start: ' + SysErrorMessage(Code)
    else if (Code <> 0) and (Problem = '') then
      Problem := 'Something went wrong. Check your internet connection and try again.';
  finally
    Progress.Hide;
  end;
  if Problem <> '' then
    Result := Problem + #13#10#13#10 + 'Details: ' + ExpandConstant('{log}');
end;
