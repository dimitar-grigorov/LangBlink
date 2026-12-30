; Per-user setup into %LOCALAPPDATA%\Programs\LangBlink, a folder self-update can write; silent: /VERYSILENT /AUTOSTART=0|1
#define Root AddBackslash(SourcePath) + "..\"
#define Exe Root + "bin\LangBlink.exe"
#define Version GetStringFileInfo(Exe, "ProductVersion")
#define Copyright GetStringFileInfo(Exe, "LegalCopyright")
#define Summary GetStringFileInfo(Exe, "Comments")

[Setup]
AppId=LangBlink
AppName=LangBlink
AppVersion={#Version}
AppPublisher=Dimitar Grigorov
AppPublisherURL=https://github.com/dimitar-grigorov/LangBlink
; Apps & Features' "Help link" and "Update info" rows, and the wizard's About box
AppSupportURL=https://github.com/dimitar-grigorov/LangBlink/issues
AppUpdatesURL=https://github.com/dimitar-grigorov/LangBlink/releases
AppCopyright={#Copyright}
AppComments={#Summary}
; otherwise the setup's Copyright and OriginalFilename are empty
VersionInfoVersion={#Version}
VersionInfoCopyright={#Copyright}
VersionInfoOriginalFileName=LangBlink-Setup.exe
SetupMutex=LangBlinkSetup
PrivilegesRequired=lowest
DefaultDirName={autopf}\LangBlink
; the pages are ready, progress and finish
DisableDirPage=yes
DisableProgramGroupPage=yes
; --exit in the code below closes LangBlink; the Restart Manager is for a copy that --exit does not reach
CloseApplications=yes
RestartApplications=no
; Windows 10 1607, the oldest the exe starts on
MinVersion=10.0.14393
ArchitecturesAllowed=x64compatible
WizardStyle=modern
SetupIconFile=..\src\LangBlink\Assets\app.ico
UninstallDisplayIcon={app}\LangBlink.exe
; no version in the name, which a self-update would leave stale
UninstallDisplayName=LangBlink
OutputDir=..\bin
OutputBaseFilename=LangBlink-Setup
Compression=lzma2/max
SolidCompression=yes

[Messages]
; the default text points at installed icons, while the boxes under it start LangBlink
FinishedLabelNoIcons=Setup has finished installing [name].
FinishedLabel=Setup has finished installing [name].

[CustomMessages]
Autostart=Start LangBlink when I sign in to Windows
Launch=Launch LangBlink now
StillRunning=LangBlink is still running. Close it, then choose Retry.
DeleteSettings=Also delete your LangBlink settings?

[Files]
Source: "{#Exe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Root}docs\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Root}LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\LangBlink"; Filename: "{app}\LangBlink.exe"; Comment: "{#Summary}"

; No [Run] and no [Tasks]: the finish page boxes are in the code, so the code decides when a silent setup starts LangBlink.

[UninstallDelete]
Type: files; Name: "{app}\LangBlink.exe.old"
Type: files; Name: "{app}\LangBlink.exe.new"
; Setup removes only a folder it created, and it did not when the folder was there before the first install
Type: dirifempty; Name: "{app}"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  ApprovedKey = 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run';
  SettingsKey = 'Software\LangBlink';
var
  AutostartBox, LaunchBox: TNewCheckBox;
  WasRunning: Boolean;

// --exit asks the running LangBlink, wherever it started from, to close and waits for it; True when one closed
function ExitLangBlink(Exe: String): Boolean;
var
  Code: Integer;
begin
  Result := FileExists(Exe) and Exec(Exe, '--exit', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

// True while a process runs the exe: Windows does not open it for writing then
function InUse(Exe: String): Boolean;
var
  Stream: TFileStream;
begin
  Result := False;
  if FileExists(Exe) then
    try
      Stream := TFileStream.Create(Exe, fmOpenReadWrite or fmShareExclusive);
      Stream.Free;
    except
      Result := True;
    end;
end;

// what the settings switch shows: the value exists and Task Manager has not disabled it (an odd first byte)
function AutostartOn: Boolean;
var
  Approved: AnsiString;
begin
  Result := RegValueExists(HKCU, RunKey, 'LangBlink') and not (RegQueryBinaryValue(HKCU, ApprovedKey, 'LangBlink', Approved) and
    (Length(Approved) > 0) and ((Ord(Approved[1]) and 1) <> 0));
end;

// the Run value as the settings switch writes it: --autostart tells a start at sign-in from one the user makes
function AutostartCommand: String;
begin
  Result := '"' + ExpandConstant('{app}\LangBlink.exe') + '" --autostart';
end;

// the value starts this copy in that form; an older form without --autostart is written again
function AutostartHere: Boolean;
var
  Command: String;
begin
  Result := RegQueryStringValue(HKCU, RunKey, 'LangBlink', Command) and
    (Lowercase(Command) = Lowercase(AutostartCommand));
end;

// as the settings switch does it: on points the value at this copy and clears Task Manager's switch
procedure SetAutostart(TurnOn: Boolean);
begin
  if TurnOn then begin
    RegDeleteValue(HKCU, ApprovedKey, 'LangBlink');
    RegWriteStringValue(HKCU, RunKey, 'LangBlink', AutostartCommand);
  end else
    RegDeleteValue(HKCU, RunKey, 'LangBlink');
end;

// the settings switch may have written the value after setup, and one of another copy is left alone
procedure RemoveAutostart;
var
  Command: String;
begin
  if RegQueryStringValue(HKCU, RunKey, 'LangBlink', Command) and (Pos(Lowercase(ExpandConstant('{app}\')), Lowercase(Command)) > 0) then begin
    RegDeleteValue(HKCU, RunKey, 'LangBlink');
    RegDeleteValue(HKCU, ApprovedKey, 'LangBlink');
  end;
end;

// /AUTOSTART=0 or 1 decides; without it a new install starts with Windows and an upgrade keeps what it finds
function WantsAutostart: Boolean;
var
  Param: String;
begin
  Param := ExpandConstant('{param:AUTOSTART}');
  if Param <> '' then
    Result := Param <> '0'
  else
    Result := (WizardForm.PrevAppDir = '') or AutostartOn;
end;

function HasSwitch(Name: String): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), Name) = 0 then
      Result := True;
end;

// a plain "winget install" runs /SILENT with the user watching; /VERYSILENT is a script, and as admin LangBlink would run elevated
function StartsAfterSilent: Boolean;
begin
  Result := WasRunning or ((WizardForm.PrevAppDir = '') and not HasSwitch('/VERYSILENT') and not IsAdmin);
end;

function FinishBox(Text: String; Checked: Boolean): TNewCheckBox;
begin
  Result := TNewCheckBox.Create(WizardForm);
  Result.Parent := WizardForm.FinishedPage;
  Result.Left := WizardForm.FinishedLabel.Left;
  Result.Width := WizardForm.FinishedLabel.Width;
  Result.Height := ScaleY(17);
  Result.Anchors := [akLeft, akTop, akRight];
  Result.Caption := Text;
  Result.Checked := Checked;
end;

procedure InitializeWizard;
begin
  AutostartBox := FinishBox(CustomMessage('Autostart'), WantsAutostart);
  LaunchBox := FinishBox(CustomMessage('Launch'), True);
end;

// Setup sizes the finish text when the install ends, so the boxes take their place under it only now
procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpFinished then begin
    AutostartBox.Top := WizardForm.FinishedLabel.Top + WizardForm.FinishedLabel.Height;
    LaunchBox.Top := AutostartBox.Top + ScaleY(24);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  // the new exe, since an installed older one may not know --exit as this one does
  ExtractTemporaryFile('LangBlink.exe');
  WasRunning := ExitLangBlink(ExpandConstant('{tmp}\LangBlink.exe'));
  Result := '';
end;

// ssDone comes after the Finish button, and in a silent setup too, where the boxes hold what WantsAutostart said
procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if CurStep = ssDone then begin
    // ticked, a value of another copy (a portable one) is taken over, as the settings switch does
    if AutostartBox.Checked and not (AutostartOn and AutostartHere) then
      SetAutostart(True)
    else if not AutostartBox.Checked and AutostartOn then
      SetAutostart(False);
    if (WizardSilent and StartsAfterSilent) or (not WizardSilent and LaunchBox.Checked) then
      Exec(ExpandConstant('{app}\LangBlink.exe'), '', '', SW_SHOWNORMAL, ewNoWait, Code);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Exe: String;
begin
  if CurUninstallStep = usUninstall then begin
    Exe := ExpandConstant('{app}\LangBlink.exe');
    ExitLangBlink(Exe);
    // a copy --exit does not reach, as one in another session: a silent uninstall goes on and leaves the exe behind
    while InUse(Exe) and not UninstallSilent and
      (MsgBox(CustomMessage('StillRunning'), mbError, MB_RETRYCANCEL) = IDRETRY) do;
    RemoveAutostart;
  end else if (CurUninstallStep = usPostUninstall) and not UninstallSilent and
     (RegKeyExists(HKCU, SettingsKey) or DirExists(ExpandConstant('{localappdata}\LangBlink'))) and
     (MsgBox(CustomMessage('DeleteSettings'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then begin
    RegDeleteKeyIncludingSubkeys(HKCU, SettingsKey);
    DelTree(ExpandConstant('{localappdata}\LangBlink'), True, True, True);
  end;
end;
