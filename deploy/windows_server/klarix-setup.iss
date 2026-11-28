; Klarix - Inno Setup installer for Windows Server (IIS)
; Requires Inno Setup 7.x (https://jrsoftware.org/isinfo.php; the script also compiles with 6.x). Decision: Inno Setup because this is a server
; installer with a classic wizard (IIS site, database, port) and no desktop app to update itself.
;
; Version, channel and file name come from the environment (the release workflow sets them):
;   KLARIX_VERSION       five-segment id, e.g. 2026.11.12.13.557 (shown to people)
;   KLARIX_CHANNEL       nightly | beta | release (empty or dev for a local build)
;   KLARIX_FILE_VERSION  technical form for the file name, e.g. 2026.11.12.13.557-beta or 2026.11.12
;   KLARIX_VERSION_INFO  four numbers for the exe metadata, e.g. 2026.11.12.13
; Without them (local build) the version is read from ..\..\version.txt and the channel is "dev".
; Signing: compile with /DSign=1 /Sklarixsign="<sign command with $f>" (the workflow does this when a certificate exists).
;
; Silent install:  klarix-setup-<version>-server.exe /VERYSILENT /SUPPRESSMSGBOXES /LOG
;   parameters: /HOST= /PORT= /DBHOST= /DBPORT= /DBNAME= /DBUSER= /DBPASSWORD=
;   On an upgrade the settings of the existing installation are kept, parameters only override them.
;   A taken port fails the setup with a complete line in the setup log instead of a dialog.
;
; Installations from before the rename (the product was called Fluxo) are recognised by the AppId and by their folders: an update keeps
; the folder names fluxo-backend, fluxo-frontend and fluxo-data (nothing is moved), a new installation uses klarix-*. The IIS site and
; pool "Fluxo" of such an installation are replaced by "Klarix" (see LegacyIisScript).

#define AppName      "Klarix"
#define AppPublisher "SushiFlux"
#define AppURL       "https://github.com/sushiflux/Klarix"

#define EnvVersion GetEnv("KLARIX_VERSION")
#if EnvVersion != ""
  #define AppVersion EnvVersion
#else
  #define VerFile FileOpen(AddBackslash(SourcePath) + "..\..\version.txt")
  #define VerLine1 FileRead(VerFile)
  #define VerLine2 FileRead(VerFile)
  #expr FileClose(VerFile)
  #define AppVersion StringChange(Trim(VerLine2), "v", "")
#endif

#define EnvChannel GetEnv("KLARIX_CHANNEL")
#if EnvChannel == ""
  #define Channel "dev"
#else
  #define Channel EnvChannel
#endif

#define EnvFileVersion GetEnv("KLARIX_FILE_VERSION")
#if EnvFileVersion != ""
  #define FileVersion EnvFileVersion
#else
  #define FileVersion AppVersion
#endif

#define EnvVersionInfo GetEnv("KLARIX_VERSION_INFO")
#if EnvVersionInfo != ""
  #define VersionInfo EnvVersionInfo
#else
  #define VersionInfo "0.0.0.0"
#endif

; Readable version: all five segments, then the channel symbol in parentheses, a release has none.
#if Channel == "beta"
  #define ChannelSymbol " (β)"
#elif Channel == "nightly"
  #define ChannelSymbol " (α)"
#elif Channel == "dev"
  #define ChannelSymbol " (</>)"
#else
  #define ChannelSymbol ""
#endif

[Setup]
; The id identifies the installation for upgrades. Do not change it once customers have installed.
AppId={{A1B2C3D4-E5F6-7890-ABCD-EF1234567890}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} v{#AppVersion}{#ChannelSymbol}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
AppUpdatesURL={#AppURL}/releases
AppCopyright=© 2026 SushiFlux
VersionInfoVersion={#VersionInfo}
VersionInfoCompany={#AppPublisher}
VersionInfoProductName={#AppName}
VersionInfoProductVersion={#VersionInfo}
VersionInfoTextVersion={#AppVersion}{#ChannelSymbol}
VersionInfoDescription={#AppName} server installer
DefaultDirName=C:\inetpub\klarix
DefaultGroupName={#AppName}
; The start menu folder of the time before the rename ("Fluxo") must not be reused: the shortcuts go to "Klarix" (see [InstallDelete]).
UsePreviousGroup=no
DisableProgramGroupPage=yes
OutputDir=output
OutputBaseFilename=klarix-setup-{#FileVersion}-server
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
WizardImageFile=assets\wizard-large-164x314.bmp,assets\wizard-large-328x628.bmp
WizardSmallImageFile=assets\wizard-small-55x55.bmp,assets\wizard-small-110x110.bmp
SetupIconFile=assets\klarix.ico
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
SetupLogging=yes
UninstallDisplayName={#AppName} v{#AppVersion}{#ChannelSymbol}
UninstallDisplayIcon={uninstallexe}
; The licence page shows the repository's LICENSE file (source-available licence). A missing file fails the compile on purpose:
; an installer without the licence text must not be built.
LicenseFile=..\..\LICENSE
#ifdef Sign
SignTool=klarixsign
SignedUninstaller=yes
#endif

[Languages]
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[Files]
Source: "portcheck.ps1"; Flags: dontcopy
; The folder names come from {code:...}: klarix-* for a new installation, fluxo-* when the installation was made before the rename.
Source: "publish\frontend\*"; DestDir: "{app}\{code:FrontendFolder}"; Flags: recursesubdirs createallsubdirs ignoreversion
Source: "publish\backend\*"; DestDir: "{app}\{code:BackendFolder}"; Flags: recursesubdirs createallsubdirs ignoreversion
; Licence files next to the program (the libfintx DLLs stay separate, unmodified files in the backend folder). LICENSE and NOTICE are
; required: an installer without them must not be built.
Source: "..\..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\NOTICE"; DestDir: "{app}"; Flags: ignoreversion
Source: "publish\backend\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist

[Dirs]
; Data lives outside the program folder and is never removed by the uninstaller (secrets, keys, ML model).
Name: "{app}\{code:DataFolder}"; Flags: uninsneveruninstall
Name: "{app}\{code:BackendFolder}\logs"

[InstallDelete]
; Legacy: what an installation from before the rename (product name Fluxo) left behind. The folders with the data and the settings
; are never touched here.
Type: files; Name: "{app}\Fluxo.url"
Type: files; Name: "{autoprograms}\Fluxo\Fluxo öffnen.lnk"
Type: files; Name: "{autoprograms}\Fluxo\Fluxo deinstallieren.lnk"
Type: dirifempty; Name: "{autoprograms}\Fluxo"
; The program files of the former assembly name; the new Klarix.Api.* files come with the update
Type: files; Name: "{app}\fluxo-backend\Fluxo.Api.*"; Check: UseLegacyFolders

[INI]
Filename: "{app}\Klarix.url"; Section: "InternetShortcut"; Key: "URL"; String: "{code:GetWebUrl}"

[UninstallDelete]
Type: files; Name: "{app}\Klarix.url"
Type: files; Name: "{app}\Fluxo.url"

[Icons]
Name: "{group}\{#AppName} öffnen"; Filename: "{app}\Klarix.url"
Name: "{group}\{#AppName} deinstallieren"; Filename: "{uninstallexe}"

[Code]

const
  SiteName       = 'Klarix';
  // Legacy: IIS site and application pool of the time before the rename
  LegacySiteName = 'Fluxo';
  DefaultPort    = '8080';

var
  ConfigPage: TInputQueryWizardPage;
  DbPage: TInputQueryWizardPage;
  ConfigHint: TNewStaticText;
  DbHint: TNewStaticText;
  IsUpgrade: Boolean;
  ExistingJwtSecret: String;
  ExistingEncryptionKey: String;
  ExistingPreviousKey: String;
  ExistingAllowedHosts: String;
  GeneratedJwtSecret: String;
  GeneratedEncryptionKey: String;
  ExcludedRanges: TStringList;
  // 0 = not decided yet, 1 = klarix-* folders, 2 = fluxo-* folders of an installation from before the rename
  FolderMode: Integer;

  // state of the port dialog (Pascal Script has no closures, the handlers share these)
  PdEdit: TNewEdit;
  PdStatus: TNewStaticText;
  PdOk: TNewButton;
  PdForm: TSetupForm;
  PdFree: Boolean;

function ValidateConfigPage(): String; forward;
function ValidateDbPage(): String; forward;

// ---------------------------------------------------------------- small helpers

function NowText(): String;
begin
  Result := GetDateTimeString('yyyy/mm/dd hh:nn:ss', '-', ':');
end;

function PsQuote(const S: String): String;
var
  T: String;
begin
  T := S;
  StringChangeEx(T, '''', '''''', True);
  Result := T;
end;

function JsonEscape(const S: String): String;
var
  T: String;
begin
  T := S;
  StringChangeEx(T, '\', '\\', True);
  StringChangeEx(T, '"', '\"', True);
  Result := T;
end;

// Only these characters may reach a PowerShell command line or the connection string unquoted.
function IsSafeToken(const S: String; AllowAt: Boolean): Boolean;
var
  I: Integer;
  C: Char;
begin
  Result := Length(S) > 0;
  for I := 1 to Length(S) do
  begin
    C := S[I];
    if not (((C >= 'a') and (C <= 'z')) or ((C >= 'A') and (C <= 'Z')) or ((C >= '0') and (C <= '9'))
            or (C = '_') or (C = '-') or (C = '.') or (AllowAt and (C = '@'))) then
    begin
      Result := False;
      Exit;
    end;
  end;
end;

// Which folder names this installation uses. A folder set from before the rename (fluxo-backend with its appsettings.Production.json) is
// kept as it is, never moved or renamed (permissions, locked files). Decided once, after the installation folder is final.
function UseLegacyFolders(): Boolean;
var
  AppDir: String;
begin
  if FolderMode = 0 then
  begin
    AppDir := ExpandConstant('{app}');
    if FileExists(AppDir + '\fluxo-backend\appsettings.Production.json')
       and (not FileExists(AppDir + '\klarix-backend\appsettings.Production.json')) then
      FolderMode := 2
    else
      FolderMode := 1;
    Log('Folder names: ' + IntToStr(FolderMode) + ' (1 = klarix-*, 2 = fluxo-* of an installation from before the rename)');
  end;
  Result := FolderMode = 2;
end;

function BackendFolder(Param: String): String;
begin
  if UseLegacyFolders() then Result := 'fluxo-backend' else Result := 'klarix-backend';
end;

function FrontendFolder(Param: String): String;
begin
  if UseLegacyFolders() then Result := 'fluxo-frontend' else Result := 'klarix-frontend';
end;

function DataFolder(Param: String): String;
begin
  if UseLegacyFolders() then Result := 'fluxo-data' else Result := 'klarix-data';
end;

function RunPS(Script: String): Integer;
var
  TmpFile: String;
  Code: Integer;
begin
  TmpFile := ExpandConstant('{tmp}\klarix_ps.ps1');
  SaveStringToFile(TmpFile, Script, False);
  if not Exec('powershell.exe',
    '-NonInteractive -ExecutionPolicy Bypass -File "' + TmpFile + '"',
    '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Code := -1;
  DeleteFile(TmpFile);
  Result := Code;
end;

// ---------------------------------------------------------------- copyable errors

function BuildErrorText(const Title, Msg, Details, Code: String): String;
begin
  Result := Title + #13#10#13#10 + Msg;
  if Details <> '' then
    Result := Result + #13#10#13#10 + 'Technische Details:' + #13#10 + Details;
  Result := Result + #13#10#13#10
    + 'Fehlercode: ' + Code + #13#10
    + 'Version: {#AppName} v{#AppVersion}{#ChannelSymbol}' + #13#10
    + 'Zeit: ' + NowText() + #13#10
    + 'Setup-Log: ' + ExpandConstant('{log}');
end;

function SendMessage(hWnd: HWND; Msg: UINT; wParam: Longint; lParam: Longint): Longint;
  external 'SendMessageW@user32.dll stdcall';

var
  ErrMemo: TNewMemo;
  ErrCopied: TNewStaticText;

procedure ErrCopyClick(Sender: TObject);
begin
  ErrMemo.SelectAll;
  SendMessage(ErrMemo.Handle, $0301, 0, 0);   // WM_COPY: the whole text goes to the clipboard
  ErrMemo.SelStart := 0;
  ErrMemo.SelLength := 0;
  // fixed-size label, so nothing moves
  ErrCopied.Caption := 'Kopiert';
end;

// Shows an error in a window with selectable text and a "Kopieren" button (message, details, code, version, time).
// Without a screen (silent install) the complete text goes to the setup log only.
procedure ShowCopyableError(const Title, Msg, Details, Code: String);
var
  Text: String;
  Form: TSetupForm;
  CopyBtn, CloseBtn: TNewButton;
begin
  Text := BuildErrorText(Title, Msg, Details, Code);
  Log('ERROR ' + Code + ': ' + Msg + ' | ' + Details);
  if WizardSilent then Exit;

  Form := CreateCustomForm(ScaleX(520), ScaleY(330), False, True);
  try
    Form.Caption := Title;
    Form.Position := poScreenCenter;

    ErrMemo := TNewMemo.Create(Form);
    ErrMemo.Parent := Form;
    ErrMemo.Left := ScaleX(12);
    ErrMemo.Top := ScaleY(12);
    ErrMemo.Width := Form.ClientWidth - ScaleX(24);
    ErrMemo.Height := Form.ClientHeight - ScaleY(64);
    ErrMemo.ReadOnly := True;
    ErrMemo.ScrollBars := ssVertical;
    ErrMemo.WordWrap := True;
    ErrMemo.Text := Text;

    CopyBtn := TNewButton.Create(Form);
    CopyBtn.Parent := Form;
    CopyBtn.Caption := 'Kopieren';
    CopyBtn.Left := ScaleX(12);
    CopyBtn.Top := Form.ClientHeight - ScaleY(40);
    CopyBtn.Width := ScaleX(96);
    CopyBtn.Height := ScaleY(26);
    CopyBtn.OnClick := @ErrCopyClick;

    ErrCopied := TNewStaticText.Create(Form);
    ErrCopied.Parent := Form;
    ErrCopied.Caption := '';
    ErrCopied.AutoSize := False;
    ErrCopied.Left := ScaleX(116);
    ErrCopied.Top := Form.ClientHeight - ScaleY(34);
    ErrCopied.Width := ScaleX(120);
    ErrCopied.Height := ScaleY(16);

    CloseBtn := TNewButton.Create(Form);
    CloseBtn.Parent := Form;
    CloseBtn.Caption := 'Schließen';
    CloseBtn.ModalResult := mrOk;
    CloseBtn.Default := True;
    CloseBtn.Cancel := True;
    CloseBtn.Width := ScaleX(96);
    CloseBtn.Height := ScaleY(26);
    CloseBtn.Left := Form.ClientWidth - ScaleX(108);
    CloseBtn.Top := Form.ClientHeight - ScaleY(40);

    Form.ShowModal;
  finally
    Form.Free;
  end;
end;

// ---------------------------------------------------------------- ports (real bind test)

function ReadKey(const Lines: TArrayOfString; const Key: String): String;
var
  I, P: Integer;
begin
  Result := '';
  for I := 0 to GetArrayLength(Lines) - 1 do
  begin
    P := Pos('=', Lines[I]);
    if (P > 0) and (Copy(Lines[I], 1, P - 1) = Key) then
    begin
      Result := Trim(Copy(Lines[I], P + 1, Length(Lines[I])));
      Exit;
    end;
  end;
end;

// Runs portcheck.ps1 (a real bind on the wildcard addresses). Status is free, own, taken, invalid, excluded or error.
procedure RunPortCheck(Port: Integer; var Status, HolderText, Suggest: String);
var
  OutFile, Pid, Path: String;
  Lines: TArrayOfString;
  Code: Integer;
begin
  Status := 'error';
  HolderText := '';
  Suggest := '';
  ExtractTemporaryFile('portcheck.ps1');
  OutFile := ExpandConstant('{tmp}\portcheck.out');
  DeleteFile(OutFile);
  if not Exec('powershell.exe',
    '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + ExpandConstant('{tmp}\portcheck.ps1')
    + '" -Port ' + IntToStr(Port) + ' -OwnSite "' + SiteName + ',' + LegacySiteName + '" -OutFile "' + OutFile + '"',
    '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Exit;
  if not LoadStringsFromFile(OutFile, Lines) then Exit;
  Status := ReadKey(Lines, 'STATUS');
  Suggest := ReadKey(Lines, 'SUGGEST');
  HolderText := ReadKey(Lines, 'HOLDER');
  Pid := ReadKey(Lines, 'HOLDERPID');
  Path := ReadKey(Lines, 'HOLDERPATH');
  if (HolderText <> '') and (Pid <> '') then HolderText := HolderText + ' (PID ' + Pid + ')';
  if (HolderText = '') and (Pid <> '') then HolderText := 'PID ' + Pid;
  if (HolderText <> '') and (Path <> '') then HolderText := HolderText + #13#10 + Path;
  if Status = 'error' then HolderText := ReadKey(Lines, 'ERROR');
  Log('Port check ' + IntToStr(Port) + ': ' + Status + ' ' + HolderText);
end;

procedure LoadExcludedRanges();
var
  OutFile: String;
  Lines: TArrayOfString;
  Code, I, P: Integer;
begin
  ExcludedRanges := TStringList.Create;
  ExtractTemporaryFile('portcheck.ps1');
  OutFile := ExpandConstant('{tmp}\portexcl.out');
  DeleteFile(OutFile);
  if Exec('powershell.exe',
    '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + ExpandConstant('{tmp}\portcheck.ps1')
    + '" -ListExcluded -OutFile "' + OutFile + '"', '', SW_HIDE, ewWaitUntilTerminated, Code) then
    if LoadStringsFromFile(OutFile, Lines) then
      for I := 0 to GetArrayLength(Lines) - 1 do
      begin
        P := Pos('EXCLUDED=', Lines[I]);
        if P = 1 then ExcludedRanges.Add(Copy(Lines[I], 10, Length(Lines[I])));
      end;
end;

function IsPortExcluded(Port: Integer): Boolean;
var
  I, P, A, B: Integer;
begin
  Result := False;
  for I := 0 to ExcludedRanges.Count - 1 do
  begin
    P := Pos('-', ExcludedRanges[I]);
    A := StrToIntDef(Copy(ExcludedRanges[I], 1, P - 1), -1);
    B := StrToIntDef(Copy(ExcludedRanges[I], P + 1, 10), -1);
    if (Port >= A) and (Port <= B) then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

// Instant checks without any bind: number, 1024-65535, not excluded. Empty string = fine.
function ValidatePortText(const Text: String): String;
var
  P: Integer;
begin
  P := StrToIntDef(Trim(Text), 0);
  if (Trim(Text) = '') or (IntToStr(P) <> Trim(Text)) then
    Result := 'Der Port muss eine Zahl sein.'
  else if (P < 1024) or (P > 65535) then
    Result := 'Der Port muss zwischen 1024 und 65535 liegen.'
  else if IsPortExcluded(P) then
    Result := 'Port ' + IntToStr(P) + ' ist von Windows reserviert (ausgeschlossener Portbereich).'
  else
    Result := '';
end;

// Real bind test of the typed port; closes the dialog when it is free, otherwise says who holds it.
procedure PdOkClick(Sender: TObject);
var
  Status, Holder, Suggest: String;
begin
  PdStatus.Caption := 'Prüfe Port ' + Trim(PdEdit.Text) + ' ...';
  PdStatus.Repaint;
  RunPortCheck(StrToInt(Trim(PdEdit.Text)), Status, Holder, Suggest);
  if (Status = 'free') or (Status = 'own') then
  begin
    PdFree := True;
    PdForm.Close;   // the dialog result is read from PdFree
  end
  else
  begin
    PdFree := False;
    if Suggest <> '' then
      PdStatus.Caption := 'Port ' + Trim(PdEdit.Text) + ' ist belegt (' + Holder + '). Vorschlag: ' + Suggest + '.'
    else
      PdStatus.Caption := 'Port ' + Trim(PdEdit.Text) + ' ist belegt (' + Holder + ').';
  end;
end;

// Instant checks on every key press: number, 1024-65535, not excluded. The real bind follows on the button.
procedure PdEditChange(Sender: TObject);
var
  Msg: String;
begin
  PdFree := False;
  Msg := ValidatePortText(PdEdit.Text);
  if Msg <> '' then
  begin
    PdStatus.Caption := Msg;
    PdOk.Enabled := False;
  end
  else
  begin
    PdStatus.Caption := '';
    PdOk.Caption := 'Port ' + Trim(PdEdit.Text) + ' verwenden';
    PdOk.Enabled := True;
  end;
end;

// Own dialog for a taken port (skill: shipped builds). Returns the chosen free port, or '' on cancel.
function AskForFreePort(Port: Integer; const Holder, Suggest: String): String;
var
  Form: TSetupForm;
  Head, Who, Hint, FieldLabel: TNewStaticText;
  CancelBtn: TNewButton;
  W: Integer;
begin
  Result := '';
  Form := CreateCustomForm(ScaleX(480), ScaleY(260), False, True);
  try
    Form.Caption := 'Port ' + IntToStr(Port) + ' ist belegt';
    Form.Position := poScreenCenter;
    W := Form.ClientWidth - ScaleX(24);

    Head := TNewStaticText.Create(Form);
    Head.Parent := Form;
    Head.AutoSize := False;
    Head.Left := ScaleX(12);
    Head.Top := ScaleY(12);
    Head.Width := W;
    Head.Height := ScaleY(18);
    Head.Font.Style := [fsBold];
    Head.Caption := 'Port ' + IntToStr(Port) + ' wird bereits von einem anderen Programm verwendet.';

    Who := TNewStaticText.Create(Form);
    Who.Parent := Form;
    Who.AutoSize := False;
    Who.WordWrap := True;
    Who.Left := ScaleX(12);
    Who.Top := ScaleY(36);
    Who.Width := W;
    Who.Height := ScaleY(48);
    if Holder <> '' then
      Who.Caption := 'Belegt von: ' + Holder
    else
      Who.Caption := 'Das belegende Programm konnte nicht ermittelt werden.';

    Hint := TNewStaticText.Create(Form);
    Hint.Parent := Form;
    Hint.AutoSize := False;
    Hint.Left := ScaleX(12);
    Hint.Top := ScaleY(88);
    Hint.Width := W;
    Hint.Height := ScaleY(18);
    if Suggest <> '' then
      Hint.Caption := 'Vorschlag: Port ' + Suggest + ' ist frei.'
    else
      Hint.Caption := 'Es wurde kein freier Port gefunden, gib bitte einen anderen ein.';

    FieldLabel := TNewStaticText.Create(Form);
    FieldLabel.Parent := Form;
    FieldLabel.Caption := 'Anderen Port eingeben (1024-65535):';
    FieldLabel.Left := ScaleX(12);
    FieldLabel.Top := ScaleY(118);

    PdEdit := TNewEdit.Create(Form);
    PdEdit.Parent := Form;
    PdEdit.Left := ScaleX(12);
    PdEdit.Top := ScaleY(136);
    PdEdit.Width := ScaleX(100);
    PdEdit.Text := Suggest;
    PdEdit.OnChange := @PdEditChange;

    PdStatus := TNewStaticText.Create(Form);
    PdStatus.Parent := Form;
    PdStatus.AutoSize := False;
    PdStatus.WordWrap := True;
    PdStatus.Left := ScaleX(12);
    PdStatus.Top := ScaleY(166);
    PdStatus.Width := W;
    PdStatus.Height := ScaleY(34);

    PdOk := TNewButton.Create(Form);
    PdOk.Parent := Form;
    PdOk.Caption := 'Port verwenden';
    PdOk.OnClick := @PdOkClick;
    PdOk.Default := True;
    PdOk.Width := ScaleX(150);
    PdOk.Height := ScaleY(26);
    PdOk.Left := Form.ClientWidth - ScaleX(12 + 150 + 8 + 96);
    PdOk.Top := Form.ClientHeight - ScaleY(40);
    PdOk.Enabled := False;

    CancelBtn := TNewButton.Create(Form);
    CancelBtn.Parent := Form;
    CancelBtn.Caption := 'Abbrechen';
    CancelBtn.ModalResult := mrCancel;
    CancelBtn.Cancel := True;
    CancelBtn.Width := ScaleX(96);
    CancelBtn.Height := ScaleY(26);
    CancelBtn.Left := Form.ClientWidth - ScaleX(12 + 96);
    CancelBtn.Top := Form.ClientHeight - ScaleY(40);

    PdForm := Form;
    PdFree := False;
    PdEditChange(nil);

    Form.ShowModal;
    if PdFree then
      Result := Trim(PdEdit.Text);
  finally
    Form.Free;
  end;
end;

// Checks Port (a string from the page or a parameter). Returns the usable port, or '' when nothing usable was chosen.
// With a screen a taken port opens the dialog, without one it fails with a complete log line.
function ResolvePort(const Wanted: String; var ChosenPort: String): Boolean;
var
  Status, Holder, Suggest, Msg: String;
  P: Integer;
begin
  Result := False;
  ChosenPort := Trim(Wanted);
  Msg := ValidatePortText(ChosenPort);
  if Msg <> '' then
  begin
    ShowCopyableError('Ungültiger Port', Msg, 'Port: ' + ChosenPort, 'KLARIX-PORT-INVALID');
    Exit;
  end;
  P := StrToInt(ChosenPort);
  RunPortCheck(P, Status, Holder, Suggest);
  if (Status = 'free') or (Status = 'own') then
  begin
    Result := True;
    Exit;
  end;
  if Status = 'error' then
  begin
    ShowCopyableError('Portprüfung fehlgeschlagen', 'Die Prüfung von Port ' + ChosenPort + ' ist fehlgeschlagen.', Holder, 'KLARIX-PORT-CHECK');
    Exit;
  end;
  // taken, invalid or excluded
  if WizardSilent then
  begin
    ShowCopyableError('Port belegt',
      'Port ' + ChosenPort + ' ist belegt. Setze mit /PORT=<Zahl> einen anderen Port.' + #13#10
      + 'Belegt von: ' + Holder + #13#10 + 'Vorschlag: ' + Suggest,
      'Port ' + ChosenPort + ', Status ' + Status, 'KLARIX-PORT-TAKEN');
    Exit;
  end;
  ChosenPort := AskForFreePort(P, Holder, Suggest);
  Result := ChosenPort <> '';
end;

// ---------------------------------------------------------------- secrets

// The backend refuses short keys, the known placeholders of older versions and every value starting with CHANGE (SecretsGuard).
// Such a key on an upgrade is replaced and the old value is kept as Encryption:PreviousKey, so stored bank logins stay readable.
// The last value is a placeholder that older versions shipped under the former product name. It stays on the list for good: renaming it
// would let an installation that still carries it pass.
function IsWeakSecret(S: String): Boolean;
begin
  Result := (Length(S) < 32) or (Uppercase(Copy(S, 1, 6)) = 'CHANGE') or (S = 'FluxoFallback-ReinstallRequired-000000000000');
end;

function GenerateSecret(): String;
var
  TmpFile: String;
  Raw: AnsiString;
begin
  Result := '';
  TmpFile := ExpandConstant('{tmp}\klarix_secret.txt');
  DeleteFile(TmpFile);
  RunPS('$s = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32));'
      + '[IO.File]::WriteAllText(''' + PsQuote(TmpFile) + ''', $s)');
  if FileExists(TmpFile) then
  begin
    LoadStringFromFile(TmpFile, Raw);
    DeleteFile(TmpFile);
    Result := Trim(String(Raw));
  end;
  // A predictable fallback value would be a published key: no value is better than a known one.
  if Length(Result) < 32 then
    Result := '';
end;

// ---------------------------------------------------------------- downloads and prerequisites

function DownloadFile(Url: String; Dest: String): Boolean;
var
  Script: String;
begin
  Script := '[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12' + #13#10
          + 'try { Start-BitsTransfer -Source ''' + PsQuote(Url) + ''' -Destination ''' + PsQuote(Dest) + ''' -ErrorAction Stop }' + #13#10
          + 'catch { Invoke-WebRequest -Uri ''' + PsQuote(Url) + ''' -OutFile ''' + PsQuote(Dest) + ''' -UseBasicParsing }';
  RunPS(Script);
  Result := FileExists(Dest);
end;

// The download is run as administrator, so it only runs when Windows verifies a valid Microsoft signature.
function IsMicrosoftSigned(const FileName: String): Boolean;
begin
  Result := RunPS('$s = Get-AuthenticodeSignature -FilePath ''' + PsQuote(FileName) + '''' + #13#10
                + 'if ($s.Status -ne ''Valid'' -or $s.SignerCertificate.Subject -notmatch ''O=Microsoft Corporation'') { exit 41 }' + #13#10
                + 'exit 0') = 0;
end;

function IISInstalled(): Boolean;
begin
  Result := FileExists(ExpandConstant('{sys}\inetsrv\iisreset.exe'));
end;

// The IIS module is shared by every Hosting Bundle version and does not say which runtime is installed, so the runtime is checked separately:
// Klarix runs on ASP.NET Core 11, and a server that only has the Hosting Bundle of an older version (e.g. 10) cannot start it.
function AspNetCoreModuleInstalled(): Boolean;
begin
  Result := FileExists(ExpandConstant('{sys}\inetsrv\aspnetcorev2.dll'));
end;

// True when a released ASP.NET Core 11.x shared runtime is installed (folder name "11.<minor>.<patch>", previews contain a "-")
function AspNetCoreRuntime11Installed(): Boolean;
var
  FindRec: TFindRec;
begin
  Result := False;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.AspNetCore.App\11.*'), FindRec) then
  begin
    try
      repeat
        if ((FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0) and (Pos('-', FindRec.Name) = 0) then
          Result := True;
      until Result or not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

// Empty when the ASP.NET Core 11 Hosting Bundle is complete, otherwise a German sentence part that names what is missing
function HostingBundleMissing(): String;
begin
  Result := '';
  if (not AspNetCoreModuleInstalled()) and (not AspNetCoreRuntime11Installed()) then
    Result := 'das ASP.NET-Core-Modul für IIS und die ASP.NET Core Laufzeit 11'
  else if not AspNetCoreModuleInstalled() then
    Result := 'das ASP.NET-Core-Modul für IIS (aspnetcorev2.dll)'
  else if not AspNetCoreRuntime11Installed() then
    Result := 'die ASP.NET Core Laufzeit 11 (installiert ist höchstens eine ältere Version)';
end;

// 0 = installed, 1 = restart needed, 2 = failed (error already shown)
function InstallIIS(): Integer;
var
  Script: String;
  Code: Integer;
begin
  Script := '$t = (Get-WmiObject Win32_OperatingSystem).ProductType' + #13#10
          + 'if ($t -ne 1) {' + #13#10
          + '  $r = Install-WindowsFeature -Name Web-Server,Web-Default-Doc,Web-Static-Content,Web-Http-Errors,Web-ISAPI-Ext,Web-ISAPI-Filter,Web-Mgmt-Console -IncludeManagementTools' + #13#10
          + '  if (-not $r.Success) { exit 20 }' + #13#10
          + '  if ($r.RestartNeeded -eq "Yes") { exit 3010 }' + #13#10
          + '} else {' + #13#10
          + '  $fs = "IIS-WebServerRole","IIS-WebServer","IIS-StaticContent","IIS-DefaultDocument","IIS-HttpErrors","IIS-ISAPIExtensions","IIS-ISAPIFilter","IIS-ManagementConsole"' + #13#10
          + '  foreach ($f in $fs) { Enable-WindowsOptionalFeature -Online -FeatureName $f -NoRestart | Out-Null }' + #13#10
          + '}';
  Code := RunPS(Script);
  if Code = 3010 then
    Result := 1
  else if Code = 0 then
    Result := 0
  else
  begin
    ShowCopyableError('IIS konnte nicht installiert werden',
      'Das Windows-Feature "Webserver (IIS)" konnte nicht aktiviert werden.',
      'PowerShell-Exitcode ' + IntToStr(Code), 'KLARIX-IIS-FEATURE-' + IntToStr(Code));
    Result := 2;
  end;
end;

function InstallHostingBundle(): Boolean;
var
  TmpFile: String;
  Code: Integer;
begin
  Result := False;
  TmpFile := ExpandConstant('{tmp}\dotnet-hosting.exe');
  if not DownloadFile('https://aka.ms/dotnet/11.0/dotnet-hosting-win.exe', TmpFile) then
  begin
    ShowCopyableError('Download fehlgeschlagen',
      'Das ASP.NET Core 11 Hosting Bundle konnte nicht heruntergeladen werden. Es fehlt: ' + HostingBundleMissing() + '. Bitte das Hosting Bundle 11 manuell installieren und das Setup erneut starten.',
      'Quelle: https://aka.ms/dotnet/11.0/dotnet-hosting-win.exe' + #13#10 + 'Manueller Download: https://dotnet.microsoft.com/download/dotnet/11.0',
      'KLARIX-HOSTING-DOWNLOAD');
    Exit;
  end;
  if not IsMicrosoftSigned(TmpFile) then
  begin
    DeleteFile(TmpFile);
    ShowCopyableError('Signatur ungültig',
      'Die heruntergeladene Datei trägt keine gültige Microsoft-Signatur und wird nicht ausgeführt.',
      'Quelle: https://aka.ms/dotnet/11.0/dotnet-hosting-win.exe', 'KLARIX-HOSTING-SIGNATURE');
    Exit;
  end;
  if (not Exec(TmpFile, '/install /quiet /norestart', '', SW_HIDE, ewWaitUntilTerminated, Code))
     or ((Code <> 0) and (Code <> 3010)) then
  begin
    DeleteFile(TmpFile);
    ShowCopyableError('Installation fehlgeschlagen',
      'Das ASP.NET Core 11 Hosting Bundle konnte nicht installiert werden.',
      'Exitcode ' + IntToStr(Code), 'KLARIX-HOSTING-INSTALL-' + IntToStr(Code));
    Exit;
  end;
  DeleteFile(TmpFile);
  Exec(ExpandConstant('{sys}\inetsrv\iisreset.exe'), '/noforce', '', SW_HIDE, ewWaitUntilTerminated, Code);
  // The installer reported success: check that what Klarix needs is really there now (never trust the exit code alone)
  if HostingBundleMissing() <> '' then
  begin
    ShowCopyableError('Hosting Bundle unvollständig',
      'Die Installation des ASP.NET Core 11 Hosting Bundle ist durchgelaufen, es fehlt aber weiterhin: ' + HostingBundleMissing() + '.',
      'Geprüft: ' + ExpandConstant('{sys}\inetsrv\aspnetcorev2.dll') + ' und ' + ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.AspNetCore.App\11.*'),
      'KLARIX-HOSTING-INCOMPLETE');
    Exit;
  end;
  Result := True;
end;

// PowerShell for the IIS site and application pool of the time before the rename (both named "Fluxo"). They are touched only when the
// physical path of the site lies inside the installation folder, so a site of that name that belongs to something else stays alone.
// Without Remove the site and pool are only stopped (the port is free again for the port check, and nothing is lost if the setup stops).
// With Remove the access rights of the old pool identity are taken away from the installation folders first (the account name no longer
// resolves once the pool is gone), then site and pool are removed; the new site "Klarix" replaces them. The module WebAdministration
// must be loaded by the caller.
function LegacyIisScript(const AppDir: String; Remove: Boolean): String;
begin
  Result :=
      '$legacyRoot = ''' + PsQuote(AppDir) + '''.TrimEnd(''\'')' + #13#10
    + '$legacySite = Get-Website -Name "' + LegacySiteName + '" -EA SilentlyContinue' + #13#10
    + 'if ($legacySite -and (([Environment]::ExpandEnvironmentVariables([string]$legacySite.physicalPath).TrimEnd(''\'') + ''\'').StartsWith($legacyRoot + ''\'', [StringComparison]::OrdinalIgnoreCase))) {' + #13#10
    + '  Stop-Website "' + LegacySiteName + '" -EA SilentlyContinue' + #13#10
    + '  Stop-WebAppPool "' + LegacySiteName + '" -EA SilentlyContinue' + #13#10;
  if Remove then
    Result := Result
      + '  foreach ($sub in '''', ''fluxo-data'', ''klarix-data'', ''fluxo-backend\logs'', ''klarix-backend\logs'', ''fluxo-backend\appsettings.Production.json'', ''klarix-backend\appsettings.Production.json'') {' + #13#10
      + '    $path = if ($sub) { Join-Path $legacyRoot $sub } else { $legacyRoot }' + #13#10
      + '    if (Test-Path -LiteralPath $path) { icacls $path /remove "IIS AppPool\' + LegacySiteName + '" | Out-Null }' + #13#10
      + '  }' + #13#10
      + '  Remove-Website "' + LegacySiteName + '" -EA SilentlyContinue' + #13#10
      + '  if (Test-Path "IIS:\AppPools\' + LegacySiteName + '") { Remove-WebAppPool "' + LegacySiteName + '" -EA SilentlyContinue }' + #13#10;
  Result := Result + '}' + #13#10;
end;

procedure ShowStep(Msg: String; Progress: Integer);
begin
  WizardForm.PreparingLabel.Caption := Msg;
  WizardForm.ProgressGauge.Position := Progress;
  WizardForm.Refresh;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Script, ChosenPort, Final0, Missing: String;
  IisState: Integer;
begin
  Result := '';
  NeedsRestart := False;

  // From here on the installation folder is final: decide the folder names (see UseLegacyFolders)
  FolderMode := 0;
  UseLegacyFolders();

  ShowStep('Schritt 1 von 4: Prüfe laufende Klarix-Installation...', 0);
  Script := 'Import-Module WebAdministration -EA SilentlyContinue' + #13#10
          + 'if (Get-Website -Name "' + SiteName + '" -EA SilentlyContinue) {' + #13#10
          + '  Stop-Website "' + SiteName + '" -EA SilentlyContinue' + #13#10
          + '  Stop-WebAppPool "' + SiteName + '" -EA SilentlyContinue }' + #13#10
          + LegacyIisScript(ExpandConstant('{app}'), False);
  RunPS(Script);

  // The wizard pages validate every key press; parameters of a silent install skip them, so check again.
  Final0 := ValidateConfigPage();
  if Final0 = '' then Final0 := ValidateDbPage();
  if Final0 <> '' then
  begin
    ShowCopyableError('Ungültige Eingabe', Final0, 'Parameter /HOST /PORT /DBHOST /DBPORT /DBNAME /DBUSER', 'KLARIX-INPUT-INVALID');
    Result := Final0;
    Exit;
  end;

  // The site is stopped now, so its own port is free again: the final, real bind test.
  ShowStep('Schritt 2 von 4: Prüfe Port...', 20);
  if not ResolvePort(ConfigPage.Values[1], ChosenPort) then
  begin
    Result := 'Es wurde kein nutzbarer Port gewählt. Details stehen im Setup-Log.';
    Exit;
  end;
  ConfigPage.Values[1] := ChosenPort;

  // Secrets are created before anything is installed, so a failure aborts cleanly instead of writing a known value.
  if (not IsUpgrade) or IsWeakSecret(ExistingJwtSecret) then
  begin
    GeneratedJwtSecret := GenerateSecret();
    if GeneratedJwtSecret = '' then
    begin
      ShowCopyableError('Schlüssel konnten nicht erzeugt werden',
        'Der Zufallsgenerator von Windows hat keinen Schlüssel geliefert. Es wird nichts installiert.',
        'PowerShell: RandomNumberGenerator.GetBytes(32)', 'KLARIX-SECRET-JWT');
      Result := 'Die Schlüsselerzeugung ist fehlgeschlagen. Details stehen im Setup-Log.';
      Exit;
    end;
  end;
  if (not IsUpgrade) or IsWeakSecret(ExistingEncryptionKey) then
  begin
    GeneratedEncryptionKey := GenerateSecret();
    if GeneratedEncryptionKey = '' then
    begin
      ShowCopyableError('Schlüssel konnten nicht erzeugt werden',
        'Der Zufallsgenerator von Windows hat keinen Schlüssel geliefert. Es wird nichts installiert.',
        'PowerShell: RandomNumberGenerator.GetBytes(32)', 'KLARIX-SECRET-ENC');
      Result := 'Die Schlüsselerzeugung ist fehlgeschlagen. Details stehen im Setup-Log.';
      Exit;
    end;
  end;

  if not IISInstalled() then
  begin
    ShowStep('Schritt 3 von 4: IIS wird installiert – bitte warten...', 33);
    IisState := InstallIIS();
    if IisState = 1 then
    begin
      MsgBox('IIS wurde aktiviert und benötigt einen Neustart.' + #13#10
           + 'Bitte neu starten und das Setup danach erneut ausführen.',
           mbInformation, MB_OK);
      Result := 'Neustart erforderlich.';
      Exit;
    end;
    if IisState = 2 then
    begin
      Result := 'IIS konnte nicht installiert werden. Details stehen im Setup-Log.';
      Exit;
    end;
  end;

  Missing := HostingBundleMissing();
  if Missing <> '' then
  begin
    Log('ASP.NET Core 11 Hosting Bundle: es fehlt ' + Missing + ' - wird heruntergeladen und installiert.');
    ShowStep('Schritt 4 von 4: Es fehlt ' + Missing + '. Das ASP.NET Core 11 Hosting Bundle wird heruntergeladen und installiert – bitte warten...', 66);
    if not InstallHostingBundle() then
    begin
      Result := 'Das ASP.NET Core 11 Hosting Bundle konnte nicht installiert werden (es fehlt: ' + Missing + '). Details stehen im Setup-Log.';
      Exit;
    end;
  end;
  ShowStep('Vorbereitung abgeschlossen', 100);
end;

// ---------------------------------------------------------------- settings of an existing installation

// Returns the install directory of a previous installation (Klarix, or Fluxo from before the rename: same AppId) via the
// Inno Setup uninstall registry key, or an empty string if not found.
function GetPreviousInstallDir(): String;
var
  Dir: String;
begin
  Dir := '';
  if not RegQueryStringValue(HKLM,
    'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{A1B2C3D4-E5F6-7890-ABCD-EF1234567890}_is1',
    'InstallLocation', Dir) then
    RegQueryStringValue(HKLM,
      'SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\{A1B2C3D4-E5F6-7890-ABCD-EF1234567890}_is1',
      'InstallLocation', Dir);
  if (Length(Dir) > 0) and (Dir[Length(Dir)] = '\') then
    Dir := Copy(Dir, 1, Length(Dir) - 1);
  Result := Dir;
end;

// Reads appsettings.Production.json and IIS binding via PowerShell.
// Pre-fills DbPage fields, ExistingJwtSecret, and the port in ConfigPage.
// Returns True on success.
function ReadExistingSettings(InstallDir: String): Boolean;
var
  TmpFile: String;
  Script: String;
  Raw: AnsiString;
  Lines: TStringList;
begin
  Result := False;
  TmpFile := ExpandConstant('{tmp}\klarix_cfg.txt');

  // Use DbConnectionStringBuilder to safely parse the connection string,
  // then write each value on its own line (fixed order, no delimiters needed).
  Script :=
    '$dir = ''' + PsQuote(InstallDir) + '''' + #13#10
    + '$cfg = $null' + #13#10
    + 'foreach ($d in ''klarix-backend'', ''fluxo-backend'') {' + #13#10
    + '  $c = Join-Path (Join-Path $dir $d) ''appsettings.Production.json''' + #13#10
    + '  if (Test-Path $c) { $cfg = $c; break }' + #13#10
    + '}' + #13#10
    + 'if (-not $cfg) { exit 1 }' + #13#10
    + 'try {' + #13#10
    + '  $j   = Get-Content $cfg -Raw | ConvertFrom-Json' + #13#10
    + '  $csb = New-Object System.Data.Common.DbConnectionStringBuilder' + #13#10
    + '  $csb.ConnectionString = $j.ConnectionStrings.DefaultConnection' + #13#10
    + '  $iisPort = "8080"' + #13#10
    + '  try {' + #13#10
    + '    Import-Module WebAdministration -EA Stop' + #13#10
    + '    $wb = Get-WebBinding -Name "' + SiteName + '" -EA SilentlyContinue | Select-Object -First 1' + #13#10
    + '    if (-not $wb) { $wb = Get-WebBinding -Name "' + LegacySiteName + '" -EA SilentlyContinue | Select-Object -First 1 }' + #13#10
    + '    if ($wb) { $iisPort = $wb.bindingInformation.Split(":")[1] }' + #13#10
    + '  } catch {}' + #13#10
    + '  $lines = @(' + #13#10
    + '    [string]$csb["Host"],' + #13#10
    + '    [string]$csb["Port"],' + #13#10
    + '    [string]$csb["Database"],' + #13#10
    + '    [string]$csb["Username"],' + #13#10
    + '    [string]$csb["Password"],' + #13#10
    + '    [string]$j.Jwt.Secret,' + #13#10
    + '    [string]$j.Encryption.Key,' + #13#10
    + '    [string]$j.Encryption.PreviousKey,' + #13#10
    + '    [string]$j.ALLOWED_HOSTS,' + #13#10
    + '    $iisPort' + #13#10
    + '  )' + #13#10
    + '  [IO.File]::WriteAllText(''' + PsQuote(TmpFile) + ''', ($lines -join [Environment]::NewLine))' + #13#10
    + '} catch { exit 2 }';

  RunPS(Script);
  if not FileExists(TmpFile) then Exit;

  Lines := TStringList.Create;
  try
    LoadStringFromFile(TmpFile, Raw);
    DeleteFile(TmpFile);
    Lines.Text := String(Raw);
    if Lines.Count < 10 then Exit;

    if Trim(Lines[0]) <> '' then DbPage.Values[0] := Trim(Lines[0]);    // DB Host
    if Trim(Lines[1]) <> '' then DbPage.Values[1] := Trim(Lines[1]);    // DB Port
    if Trim(Lines[2]) <> '' then DbPage.Values[2] := Trim(Lines[2]);    // DB Name
    if Trim(Lines[3]) <> '' then DbPage.Values[3] := Trim(Lines[3]);    // DB User
    DbPage.Values[4]   := Lines[4];                                      // DB Password (no trim)
    ExistingJwtSecret  := Trim(Lines[5]);                                // JWT Secret
    ExistingEncryptionKey := Trim(Lines[6]);                             // Encryption Key
    ExistingPreviousKey := Trim(Lines[7]);                               // Encryption PreviousKey
    ExistingAllowedHosts := Trim(Lines[8]);                              // ALLOWED_HOSTS
    if Trim(Lines[9]) <> '' then ConfigPage.Values[1] := Trim(Lines[9]); // IIS Port
    // Pre-fill the host name of the existing installation when ALLOWED_HOSTS holds exactly one name
    if (ExistingAllowedHosts <> '') and (Pos(',', ExistingAllowedHosts) = 0) and IsSafeToken(ExistingAllowedHosts, False) then
      ConfigPage.Values[0] := ExistingAllowedHosts;

    Result := True;
  finally
    Lines.Free;
  end;
end;

// ---------------------------------------------------------------- wizard pages with live validation

function ValidateConfigPage(): String;
begin
  if Trim(ConfigPage.Values[0]) = '' then
    Result := 'Bitte Hostnamen oder IP-Adresse eingeben.'
  else if not IsSafeToken(Trim(ConfigPage.Values[0]), False) then
    Result := 'Der Hostname darf nur Buchstaben, Ziffern, Punkt und Bindestrich enthalten.'
  else
    Result := ValidatePortText(ConfigPage.Values[1]);
end;

function ValidateDbPage(): String;
var
  P: Integer;
begin
  P := StrToIntDef(Trim(DbPage.Values[1]), 0);
  if Trim(DbPage.Values[0]) = '' then
    Result := 'Bitte den PostgreSQL-Host eingeben.'
  else if not IsSafeToken(Trim(DbPage.Values[0]), False) then
    Result := 'Der Host darf nur Buchstaben, Ziffern, Punkt und Bindestrich enthalten.'
  else if (P < 1) or (P > 65535) or (IntToStr(P) <> Trim(DbPage.Values[1])) then
    Result := 'Der PostgreSQL-Port muss eine Zahl zwischen 1 und 65535 sein.'
  else if Trim(DbPage.Values[2]) = '' then
    Result := 'Bitte den Datenbanknamen eingeben.'
  else if not IsSafeToken(Trim(DbPage.Values[2]), False) then
    Result := 'Der Datenbankname darf nur Buchstaben, Ziffern, Unterstrich, Punkt und Bindestrich enthalten.'
  else if Trim(DbPage.Values[3]) = '' then
    Result := 'Bitte den PostgreSQL-Benutzernamen eingeben.'
  else if not IsSafeToken(Trim(DbPage.Values[3]), True) then
    Result := 'Der Benutzername darf nur Buchstaben, Ziffern, Unterstrich, Punkt, Bindestrich und @ enthalten.'
  else
    Result := '';
end;

procedure RefreshPageValidation();
var
  Msg: String;
begin
  if WizardForm.CurPageID = ConfigPage.ID then
  begin
    Msg := ValidateConfigPage();
    ConfigHint.Caption := Msg;
    WizardForm.NextButton.Enabled := Msg = '';
  end
  else if WizardForm.CurPageID = DbPage.ID then
  begin
    Msg := ValidateDbPage();
    DbHint.Caption := Msg;
    WizardForm.NextButton.Enabled := Msg = '';
  end;
end;

procedure PageEditChange(Sender: TObject);
begin
  RefreshPageValidation();
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = ConfigPage.ID) or (CurPageID = DbPage.ID) then
    RefreshPageValidation()
  else
    WizardForm.NextButton.Enabled := True;
end;

function AddHint(Page: TInputQueryWizardPage): TNewStaticText;
begin
  Result := TNewStaticText.Create(Page);
  Result.Parent := Page.Surface;
  Result.AutoSize := False;
  Result.WordWrap := True;
  Result.Left := 0;
  Result.Width := Page.SurfaceWidth;
  Result.Height := ScaleY(34);
  Result.Top := Page.SurfaceHeight - ScaleY(40);
  // dark red on the light wizard background (contrast above 7:1); the space is reserved, nothing moves
  Result.Font.Color := $000000A0;
  Result.Caption := '';
end;

procedure InitializeWizard();
var
  ComputerName, Status, Holder, Suggest, Param: String;
  PrevDir, DbInfo: String;
  I: Integer;
begin
  ExistingJwtSecret := '';
  ExistingEncryptionKey := '';
  ExistingPreviousKey := '';
  ExistingAllowedHosts := '';
  IsUpgrade := False;

  ComputerName := GetEnv('COMPUTERNAME');
  if ComputerName = '' then ComputerName := 'localhost';

  PrevDir := GetPreviousInstallDir();
  LoadExcludedRanges();

  ConfigPage := CreateInputQueryPage(
    wpSelectDir,
    'Server-Konfiguration',
    'Gib die Einstellungen für diesen Server ein.',
    'Diese Werte können nach der Installation in appsettings.Production.json angepasst werden.');
  ConfigPage.Add('Hostname oder IP-Adresse:', False);
  ConfigPage.Add('Port (Browser-Zugriff, 1024-65535):', False);
  ConfigPage.Values[0] := ComputerName;
  ConfigPage.Values[1] := DefaultPort;
  ConfigHint := AddHint(ConfigPage);

  if PrevDir <> '' then
    DbInfo := 'Bestehende Verbindungsdaten wurden übernommen. Das Passwort muss nicht erneut eingegeben werden.'
  else
    DbInfo := 'PostgreSQL muss erreichbar sein. Die Datenbank wird automatisch angelegt, falls sie noch nicht existiert.';

  DbPage := CreateInputQueryPage(
    ConfigPage.ID,
    'Datenbank-Konfiguration',
    'PostgreSQL-Verbindungsdaten eingeben.',
    DbInfo);
  DbPage.Add('PostgreSQL Host:', False);
  DbPage.Add('PostgreSQL Port:', False);
  DbPage.Add('Datenbankname:', False);
  DbPage.Add('Benutzername:', False);
  DbPage.Add('Passwort:', True);
  DbPage.Values[0] := 'localhost';
  DbPage.Values[1] := '5432';
  // A new installation proposes "klarix"; an update takes the name from the existing settings (an installation from before the rename
  // keeps "fluxo").
  DbPage.Values[2] := 'klarix';
  DbPage.Values[3] := 'postgres';
  DbPage.Values[4] := '';
  DbHint := AddHint(DbPage);

  if (PrevDir <> '') and ReadExistingSettings(PrevDir) then
    IsUpgrade := True;

  // Fresh install: propose a port that a real bind accepts. On an upgrade the existing port was loaded above.
  if not IsUpgrade then
  begin
    RunPortCheck(StrToInt(DefaultPort), Status, Holder, Suggest);
    if ((Status = 'taken') or (Status = 'excluded')) and (Suggest <> '') then
      ConfigPage.Values[1] := Suggest;
  end;

  // Silent installs and scripted setups: parameters override the proposals.
  Param := ExpandConstant('{param:HOST|}');
  if Param <> '' then ConfigPage.Values[0] := Param;
  Param := ExpandConstant('{param:PORT|}');
  if Param <> '' then ConfigPage.Values[1] := Param;
  Param := ExpandConstant('{param:DBHOST|}');
  if Param <> '' then DbPage.Values[0] := Param;
  Param := ExpandConstant('{param:DBPORT|}');
  if Param <> '' then DbPage.Values[1] := Param;
  Param := ExpandConstant('{param:DBNAME|}');
  if Param <> '' then DbPage.Values[2] := Param;
  Param := ExpandConstant('{param:DBUSER|}');
  if Param <> '' then DbPage.Values[3] := Param;
  Param := ExpandConstant('{param:DBPASSWORD|}');
  if Param <> '' then DbPage.Values[4] := Param;

  for I := 0 to 1 do ConfigPage.Edits[I].OnChange := @PageEditChange;
  for I := 0 to 4 do DbPage.Edits[I].OnChange := @PageEditChange;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Msg, ChosenPort: String;
begin
  Result := True;

  if CurPageID = ConfigPage.ID then
  begin
    Msg := ValidateConfigPage();
    if Msg <> '' then
    begin
      Result := False;
      Exit;
    end;
    // real bind test on the chosen port; a taken port opens the dialog with holder and proposal
    if not ResolvePort(ConfigPage.Values[1], ChosenPort) then
    begin
      Result := False;
      Exit;
    end;
    ConfigPage.Values[1] := ChosenPort;
    RefreshPageValidation();
  end;

  if CurPageID = DbPage.ID then
  begin
    Msg := ValidateDbPage();
    if Msg <> '' then Result := False;
  end;
end;

function GetWebUrl(Param: String): String;
begin
  Result := 'http://' + Trim(ConfigPage.Values[0]) + ':' + Trim(ConfigPage.Values[1]);
end;

// ---------------------------------------------------------------- write configuration and set up IIS

procedure WriteConfigFiles();
var
  AppDir, DataDir, BackDir: String;
  Host, FPort, Secret, EncKey, PrevKey, AllowedHosts, PrevJson: String;
  PgHost, PgPort, PgDb, PgUser, PgPass, ConnStr: String;
  Script, Channel: String;
  Code: Integer;
begin
  AppDir   := ExpandConstant('{app}');
  DataDir  := AppDir + '\' + DataFolder('');
  BackDir  := AppDir + '\' + BackendFolder('');
  Host     := Trim(ConfigPage.Values[0]);
  FPort    := Trim(ConfigPage.Values[1]);
  PgHost   := Trim(DbPage.Values[0]);
  PgPort   := Trim(DbPage.Values[1]);
  PgDb     := Trim(DbPage.Values[2]);
  PgUser   := Trim(DbPage.Values[3]);
  PgPass   := DbPage.Values[4];   // a password is never trimmed
  Channel  := '{#Channel}';

  // Preserve JWT secret on upgrade so existing sessions stay valid, and the encryption key, which
  // decrypts every stored FinTS bank credential: losing it makes every bank connection unusable.
  // A weak or placeholder key is replaced; the old value then becomes Encryption:PreviousKey so the backend re-encrypts
  // the stored logins with the new key at its next start.
  PrevKey := '';
  if IsUpgrade and (ExistingJwtSecret <> '') and (not IsWeakSecret(ExistingJwtSecret)) then Secret := ExistingJwtSecret else Secret := GeneratedJwtSecret;
  if IsUpgrade and (ExistingEncryptionKey <> '') and (not IsWeakSecret(ExistingEncryptionKey)) then
  begin
    EncKey := ExistingEncryptionKey;
    PrevKey := ExistingPreviousKey;
  end
  else
  begin
    EncKey := GeneratedEncryptionKey;
    if IsUpgrade then PrevKey := ExistingEncryptionKey;
  end;

  // Host names the site answers to (ALLOWED_HOSTS): the chosen name, plus names an existing installation already had.
  AllowedHosts := Host;
  if (ExistingAllowedHosts <> '') and (Pos(Lowercase(Host), Lowercase(ExistingAllowedHosts)) = 0) then
    AllowedHosts := ExistingAllowedHosts + ',' + Host
  else if ExistingAllowedHosts <> '' then
    AllowedHosts := ExistingAllowedHosts;

  if PrevKey <> '' then PrevJson := ', "PreviousKey": "' + JsonEscape(PrevKey) + '"' else PrevJson := '';

  // The password is quoted for the connection string, then everything is escaped for JSON.
  StringChangeEx(PgPass, '"', '""', True);
  ConnStr := 'Host=' + PgHost + ';Port=' + PgPort + ';Database=' + PgDb
           + ';Username=' + PgUser + ';Password="' + PgPass + '"';

  SaveStringToFile(BackDir + '\appsettings.Production.json',
    '{' + #13#10
    + '  "ConnectionStrings": { "DefaultConnection": "' + JsonEscape(ConnStr) + '" },' + #13#10
    + '  "Jwt": { "Secret": "' + JsonEscape(Secret) + '", "Issuer": "klarix-api", "Audience": "klarix-ui" },' + #13#10
    + '  "Frontend": { "Path": "' + JsonEscape(AppDir + '\' + FrontendFolder('')) + '" },' + #13#10
    + '  "Encryption": { "Key": "' + JsonEscape(EncKey) + '"' + PrevJson + ' },' + #13#10
    + '  "ALLOWED_HOSTS": "' + JsonEscape(AllowedHosts) + '",' + #13#10
    + '  "Logging": { "LogLevel": { "Default": "Warning" } }' + #13#10
    + '}',
    False);

  // Only create the database on fresh installs; on upgrades it already exists.
  if not IsUpgrade then
  begin
    Script := '$env:PGPASSWORD = ''' + PsQuote(DbPage.Values[4]) + '''' + #13#10
            + '$r = & psql -h ' + PgHost + ' -p ' + PgPort + ' -U ' + PgUser
            + ' -lqt 2>$null | Select-String "' + PgDb + '"' + #13#10
            + 'if (-not $r) { & psql -h ' + PgHost + ' -p ' + PgPort + ' -U ' + PgUser
            + ' -c "CREATE DATABASE ' + PgDb + ';" 2>$null }';
    Code := RunPS(Script);
  end;

  // Environment of the IIS app: production mode, data folder outside the program folder, release channel
  // (the backend derives the channel symbol from KLARIX_CHANNEL, a dev build sets none).
  Script := '$f = ''' + PsQuote(BackDir) + '\web.config''' + #13#10
          + '[xml]$x = Get-Content $f' + #13#10
          + '$ns = $x.configuration.location."system.webServer".aspNetCore' + #13#10
          + 'if ($ns -ne $null) {' + #13#10
          + '  $ev = $ns.environmentVariables' + #13#10
          + '  if ($ev -eq $null) {' + #13#10
          + '    $ev = $x.CreateElement("environmentVariables")' + #13#10
          + '    $ns.AppendChild($ev) | Out-Null' + #13#10
          + '  }' + #13#10
          + '  function Set-Env([string]$name, [string]$value) {' + #13#10
          + '    $node = $ev.SelectSingleNode("environmentVariable[@name=''$name'']")' + #13#10
          + '    if ($node -ne $null) { $node.SetAttribute("value", $value) }' + #13#10
          + '    else {' + #13#10
          + '      $e = $x.CreateElement("environmentVariable")' + #13#10
          + '      $e.SetAttribute("name", $name)' + #13#10
          + '      $e.SetAttribute("value", $value)' + #13#10
          + '      $ev.AppendChild($e) | Out-Null' + #13#10
          + '    }' + #13#10
          + '  }' + #13#10
          + '  Set-Env "ASPNETCORE_ENVIRONMENT" "Production"' + #13#10
          + '  Set-Env "DATA_PATH" ''' + PsQuote(DataDir) + '''' + #13#10;
  if (Channel <> 'dev') and (Channel <> '') then
    Script := Script + '  Set-Env "KLARIX_CHANNEL" "' + Channel + '"' + #13#10;
  // IIS hardening: no "Server" header of its own and a 1 MiB request body limit (the same limit the backend enforces).
  Script := Script
          + '  $sw = $x.configuration.location."system.webServer"' + #13#10
          + '  $sec = $sw.SelectSingleNode("security")' + #13#10
          + '  if ($sec -eq $null) { $sec = $x.CreateElement("security"); $sw.AppendChild($sec) | Out-Null }' + #13#10
          + '  $rf = $sec.SelectSingleNode("requestFiltering")' + #13#10
          + '  if ($rf -eq $null) { $rf = $x.CreateElement("requestFiltering"); $sec.AppendChild($rf) | Out-Null }' + #13#10
          + '  $rf.SetAttribute("removeServerHeader", "true")' + #13#10
          + '  $rl = $rf.SelectSingleNode("requestLimits")' + #13#10
          + '  if ($rl -eq $null) { $rl = $x.CreateElement("requestLimits"); $rf.AppendChild($rl) | Out-Null }' + #13#10
          + '  $rl.SetAttribute("maxAllowedContentLength", "1048576")' + #13#10;
  Script := Script + '  $x.Save($f)' + #13#10 + '}';
  Code := RunPS(Script);
end;

// Returns '' on success, else the error text of the IIS setup.
function SetupIIS(): String;
var
  AppDir, BackDir, DataDir, FPort, Script, ErrFile: String;
  Raw: AnsiString;
  Code: Integer;
begin
  AppDir  := ExpandConstant('{app}');
  BackDir := AppDir + '\' + BackendFolder('');
  DataDir := AppDir + '\' + DataFolder('');
  FPort   := Trim(ConfigPage.Values[1]);
  ErrFile := ExpandConstant('{tmp}\klarix_iis.err');
  DeleteFile(ErrFile);

  // Least privilege: only SYSTEM, the administrators and the identity of the app pool get access.
  // The pool may read the program, write logs and the data folder, and only read the secrets file.
  Script :=
      'try {' + #13#10
    + '  $ErrorActionPreference = "Stop"' + #13#10
    + '  Import-Module WebAdministration' + #13#10
    // Legacy: replace the site and pool of the time before the rename (only when they belong to this installation folder)
    + LegacyIisScript(AppDir, True)
    + '  if (-not (Test-Path "IIS:\AppPools\' + SiteName + '")) { New-WebAppPool -Name "' + SiteName + '" | Out-Null }' + #13#10
    + '  Set-ItemProperty "IIS:\AppPools\' + SiteName + '" managedRuntimeVersion ""' + #13#10
    + '  if (Get-Website -Name "' + SiteName + '" -EA SilentlyContinue) { Remove-Website "' + SiteName + '" }' + #13#10
    + '  New-Website -Name "' + SiteName + '" -PhysicalPath "' + BackDir + '" -ApplicationPool "' + SiteName + '" -Port ' + FPort + ' | Out-Null' + #13#10
    + '  $pool = "IIS AppPool\' + SiteName + '"' + #13#10
    + '  $app  = ''' + PsQuote(AppDir) + '''' + #13#10
    + '  $back = ''' + PsQuote(BackDir) + '''' + #13#10
    + '  $data = ''' + PsQuote(DataDir) + '''' + #13#10
    + '  icacls $app /inheritance:r /grant:r "*S-1-5-18:(OI)(CI)F" "*S-1-5-32-544:(OI)(CI)F" "${pool}:(OI)(CI)RX" | Out-Null' + #13#10
    + '  if ($LASTEXITCODE -ne 0) { throw "icacls (program folder) exit code $LASTEXITCODE" }' + #13#10
    + '  New-Item -ItemType Directory -Force -Path "$back\logs", $data | Out-Null' + #13#10
    + '  icacls $data /inheritance:r /grant:r "*S-1-5-18:(OI)(CI)F" "*S-1-5-32-544:(OI)(CI)F" "${pool}:(OI)(CI)M" | Out-Null' + #13#10
    + '  if ($LASTEXITCODE -ne 0) { throw "icacls (data folder) exit code $LASTEXITCODE" }' + #13#10
    + '  icacls "$back\logs" /grant:r "${pool}:(OI)(CI)M" | Out-Null' + #13#10
    + '  if ($LASTEXITCODE -ne 0) { throw "icacls (logs) exit code $LASTEXITCODE" }' + #13#10
    + '  icacls "$back\appsettings.Production.json" /inheritance:r /grant:r "*S-1-5-18:F" "*S-1-5-32-544:F" "${pool}:R" | Out-Null' + #13#10
    + '  if ($LASTEXITCODE -ne 0) { throw "icacls (secrets file) exit code $LASTEXITCODE" }' + #13#10
    + '  Start-Website "' + SiteName + '"' + #13#10
    + '  Start-Sleep -Seconds 2' + #13#10
    + '  if ((Get-Website -Name "' + SiteName + '").State -ne "Started") { throw "Die IIS-Site ' + SiteName + ' konnte auf Port ' + FPort + ' nicht gestartet werden (Status: $((Get-Website -Name ''' + SiteName + ''').State))." }' + #13#10
    + '} catch {' + #13#10
    + '  [IO.File]::WriteAllText(''' + PsQuote(ErrFile) + ''', ($_ | Out-String))' + #13#10
    + '  exit 30' + #13#10
    + '}';

  Code := RunPS(Script);
  Result := '';
  if Code <> 0 then
  begin
    Result := 'Exitcode ' + IntToStr(Code);
    if FileExists(ErrFile) then
    begin
      LoadStringFromFile(ErrFile, Raw);
      DeleteFile(ErrFile);
      Result := Result + #13#10 + Trim(String(Raw));
    end;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Err: String;
begin
  if CurStep = ssPostInstall then
  begin
    WriteConfigFiles();
    Err := SetupIIS();
    if Err <> '' then
      ShowCopyableError('IIS-Konfiguration fehlgeschlagen',
        'Die Dateien sind installiert, aber die IIS-Konfiguration ist fehlgeschlagen. Behebe die Ursache und führe das Setup erneut aus.',
        Err, 'KLARIX-IIS-SETUP');
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    // The site and pool "Klarix"; one that is still called "Fluxo" (installed before the rename, never updated) goes, too
    RunPS(
      'Import-Module WebAdministration -EA SilentlyContinue' + #13#10
      + 'if (Get-Website -Name "' + SiteName + '" -EA SilentlyContinue) {' + #13#10
      + '  Stop-Website "' + SiteName + '" -EA SilentlyContinue' + #13#10
      + '  Remove-Website "' + SiteName + '" }' + #13#10
      + 'if (Test-Path "IIS:\AppPools\' + SiteName + '") {' + #13#10
      + '  Stop-WebAppPool "' + SiteName + '" -EA SilentlyContinue' + #13#10
      + '  Remove-WebAppPool "' + SiteName + '" }' + #13#10
      + LegacyIisScript(ExpandConstant('{app}'), True));
  end;
end;
