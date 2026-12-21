; FLIX installer LAB — payload self-contained + MSIX sparse firmato (neutral + AllowExternalContent)
#ifndef MyAppVersion
#define MyAppVersion "1.0.3.0"
#endif
#ifndef MySparsePackage
#define MySparsePackage "Flix.ShellModern.Candidate.06C_1.0.3.0_neutral_desktop5_sparse.msix"
#endif
#ifndef MyOutputBaseFilename
#define MyOutputBaseFilename "FLIX-Setup-LAB-1.0.3.0-x64"
#endif
#define MyAppName "FLIX"
#ifndef MyAppPublisher
#define MyAppPublisher "FLIX-LAB"
#endif
#define FlixInnoAppGuid "B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C"
#define FlixCanonicalUninstallKey "Software\Microsoft\Windows\CurrentVersion\Uninstall\{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}_is1"
#ifndef MyDistributionSha
#define MyDistributionSha ""
#endif
#define MyMsixIdentity "Flix.ShellModern.Candidate.06C"
#define MyMsixPublisher "CN=FLIX-LAB-06C-CANDIDATE"

[Setup]
AppId={{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\Flix
DefaultGroupName=FLIX
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
Compression=lzma2/max
SolidCompression=yes
OutputBaseFilename={#MyOutputBaseFilename}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\Flix.exe
SetupIconFile=branding\flix-installer.ico
WizardImageFile=branding\flix-wizard-large.bmp
WizardSmallImageFile=branding\flix-wizard-small.bmp
UninstallDisplayName=FLIX
DisableDirPage=no
UsePreviousAppDir=yes
SetupLogging=yes
DisableReadyMemo=yes

[Languages]
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
italian.WelcomeLabel2=Questo programma installerà [name/ver] sul computer.%n%nFLIX converte e organizza file multimediali e documenti dal menu contestuale di Esplora file.
english.WelcomeLabel2=This will install [name/ver] on your computer.%n%nFLIX converts and organizes media and documents from the File Explorer context menu.
italian.ReadyDirCaption=Cartella di installazione
english.ReadyDirCaption=Installation folder

[Files]
Source: "payload\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion
Source: "packages\{#MySparsePackage}"; DestDir: "{app}\packages"; DestName: "{#MySparsePackage}"; Flags: ignoreversion
Source: "branding\flix-installer.ico"; DestDir: "{app}\branding"; Flags: ignoreversion
Source: "branding\flix-wizard-*.bmp"; DestDir: "{app}\branding"; Flags: ignoreversion
Source: "distribution-manifest.json"; Flags: dontcopy
Source: "Open-FlixInstallerTransaction.ps1"; Flags: dontcopy
Source: "FlixSparsePackageState.ps1"; Flags: dontcopy
Source: "Copy-FlixTxnHost.ps1"; Flags: dontcopy
Source: "Invoke-FlixInstallerRollback.ps1"; Flags: dontcopy
Source: "Unregister-FlixSparsePackage.ps1"; Flags: dontcopy

[Code]
var RemoveUserData: Boolean;
var InstallFailed: Boolean;
var FailedPhase: String;
var SetupExitCode: Integer;
var CopyrightPrefix: TNewStaticText;
var CopyrightLink: TNewStaticText;
var ReadyDirCaption: TNewStaticText;
var ReadyDirPath: TNewStaticText;
var UninstallCopyrightPrefix: TNewStaticText;
var UninstallCopyrightLink: TNewStaticText;
var DiagnosticsRetired: Boolean;

procedure CopyrightLinkClick(Sender: TObject);
var
  ErrorCode: Integer;
begin
  ShellExec('open', 'https://github.com/giovamolinaro', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
end;

procedure AttachCopyrightToParent(Parent: TWinControl; var Prefix, Link: TNewStaticText);
var
  Bottom: Integer;
  BaseLeft: Integer;
begin
  Bottom := Parent.ClientHeight - ScaleY(22);
  BaseLeft := ScaleX(12);
  Prefix := TNewStaticText.Create(Parent);
  Prefix.Parent := Parent;
  Prefix.AutoSize := True;
  Prefix.Font.Size := 8;
  Prefix.Caption := #169' 2026 Giovanni Molinaro – ';
  Prefix.Left := BaseLeft;
  Prefix.Top := Bottom;
  Link := TNewStaticText.Create(Parent);
  Link.Parent := Parent;
  Link.Caption := 'AxonCode';
  Link.Font.Size := 8;
  Link.Font.Style := Link.Font.Style + [fsUnderline];
  Link.Font.Color := clBlue;
  Link.Cursor := crHand;
  Link.OnClick := @CopyrightLinkClick;
  Link.Left := BaseLeft + Prefix.Width;
  Link.Top := Bottom;
end;

procedure AttachInstallerCopyright;
begin
  AttachCopyrightToParent(WizardForm, CopyrightPrefix, CopyrightLink);
end;

procedure AttachUninstallCopyright;
begin
  AttachCopyrightToParent(UninstallProgressForm, UninstallCopyrightPrefix, UninstallCopyrightLink);
end;

procedure RefreshReadyInstallPath;
begin
  if ReadyDirPath <> nil then
    ReadyDirPath.Caption := WizardDirValue;
end;

procedure CreateReadyInstallSummary;
var
  TopPos: Integer;
begin
  TopPos := WizardForm.ReadyPage.Height - ScaleY(120);
  ReadyDirCaption := TNewStaticText.Create(WizardForm.ReadyPage);
  ReadyDirCaption.Parent := WizardForm.ReadyPage;
  ReadyDirCaption.AutoSize := True;
  ReadyDirCaption.Caption := ExpandConstant('{cm:ReadyDirCaption}');
  ReadyDirCaption.Left := ScaleX(0);
  ReadyDirCaption.Top := TopPos;
  ReadyDirPath := TNewStaticText.Create(WizardForm.ReadyPage);
  ReadyDirPath.Parent := WizardForm.ReadyPage;
  ReadyDirPath.AutoSize := False;
  ReadyDirPath.WordWrap := True;
  ReadyDirPath.Left := ScaleX(0);
  ReadyDirPath.Top := TopPos + ScaleY(20);
  ReadyDirPath.Width := WizardForm.ReadyPage.Width - ScaleX(8);
  RefreshReadyInstallPath;
end;

procedure WriteInnoDiag(const Phase, Detail: String);
var
  Path: String;
begin
  if DiagnosticsRetired then
    Exit;
  Path := ExpandConstant('{localappdata}\Flix\installer-transaction\installer-inno.log');
  ForceDirectories(ExtractFilePath(Path));
  SaveStringToFile(Path, '[' + GetDateTimeString('yyyy-mm-dd hh:nn:ss', '-', ':') + '] ' + Phase + ' ' + Detail + #13#10, True);
end;

function RunChild(const Phase, Exe, Params, WorkDir: String; var ResultCode: Integer): Boolean;
var
  Started: Boolean;
begin
  Started := Exec(Exe, Params, WorkDir, SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := Started and (ResultCode = 0);
  if (Phase = 'uninstall-prune') and Result then
    DiagnosticsRetired := True;
  if Result then
    WriteInnoDiag(Phase, 'exe=' + Exe + ' wd=' + WorkDir + ' rc=' + IntToStr(ResultCode) + ' ok=true')
  else
    WriteInnoDiag(Phase, 'exe=' + Exe + ' wd=' + WorkDir + ' rc=' + IntToStr(ResultCode) + ' ok=false');
end;

function PowerShellExe: String;
begin
  Result := ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe');
end;

#include "FlixInstallerUninstallKeyAssert.inc"

function FlixRootsArgs: String;
begin
  Result := ' --payload-root "' + ExpandConstant('{app}') + '" --userdata-root "' + ExpandConstant('{localappdata}\Flix') + '"';
end;

function ReadRollbackVerdict: String;
var
  Path: String;
  Lines: TArrayOfString;
begin
  Result := '';
  Path := ExpandConstant('{localappdata}\Flix\installer-transaction\rollback-verdict.txt');
  if FileExists(Path) and LoadStringsFromFile(Path, Lines) and (GetArrayLength(Lines) > 0) then
    Result := Trim(Lines[0]);
end;

function RollbackFromHost(const Phase: String): Boolean;
var
  Params: String;
  Code: Integer;
begin
  Result := False;
  ExtractTemporaryFile('Copy-FlixTxnHost.ps1');
  ExtractTemporaryFile('Invoke-FlixInstallerRollback.ps1');
  ExtractTemporaryFile('Unregister-FlixSparsePackage.ps1');
  ExtractTemporaryFile('FlixSparsePackageState.ps1');
  Params := '-NoProfile -ExecutionPolicy RemoteSigned -File "' + ExpandConstant('{tmp}\Invoke-FlixInstallerRollback.ps1') +
    '" -PayloadRoot "' + ExpandConstant('{app}') +
    '" -UserDataRoot "' + ExpandConstant('{localappdata}\Flix') +
    '" -UninstallRegistryKey "' + UninstallKeyPath +
    '" -SparseMsix "' + ExpandConstant('{app}\packages\{#MySparsePackage}') +
    '" -ScriptRoot "' + ExpandConstant('{tmp}') +
    '" -HostDestination "' + ExpandConstant('{tmp}\flix-txn') + '"';
  Result := RunChild('txn-rollback', PowerShellExe, Params, ExpandConstant('{tmp}'), Code);
  if Result then
    WriteInnoDiag(Phase, 'txn-rollback rc=' + IntToStr(Code) + ' ok=true')
  else
    WriteInnoDiag(Phase, 'txn-rollback rc=' + IntToStr(Code) + ' ok=false');
end;

procedure NotifySetup(const Text: String);
begin
  WriteInnoDiag('ui', Text);
  if WizardSilent then
    Exit;
  SuppressibleMsgBox(Text, mbError, MB_OK, IDOK);
end;

procedure NotifyUninstall(const Text: String);
begin
  if UninstallSilent then
    Exit;
  SuppressibleMsgBox(Text, mbError, MB_OK, IDOK);
end;

procedure FailSetup(const Phase, UserMsg: String; ExitCode: Integer);
var
  Text: String;
begin
  if InstallFailed then
  begin
    WriteInnoDiag(Phase, 'FAIL suppressed exit=' + IntToStr(ExitCode));
    Exit;
  end;
  InstallFailed := True;
  FailedPhase := Phase;
  SetupExitCode := ExitCode;
  WriteInnoDiag(Phase, 'FAIL exit=' + IntToStr(ExitCode));
  Text := UserMsg + #13#10#13#10 +
    'Fase: ' + Phase + #13#10 +
    'Codice: ' + IntToStr(ExitCode) + #13#10 +
    'Log transazionale: ' + ExpandConstant('{localappdata}\Flix\installer-transaction\installer-inno.log') + #13#10 +
    'Diagnostica utente: %LOCALAPPDATA%\Flix\installer-transaction\installer-diagnostics.jsonl';
  if not WizardSilent then
    SuppressibleMsgBox(Text, mbError, MB_OK, IDOK);
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if InstallFailed and (PageID = wpFinished) then
    Result := True;
end;

function GetCustomSetupExitCode: Integer;
begin
  if InstallFailed and (SetupExitCode <> 0) then
    Result := SetupExitCode
  else
    Result := 0;
end;

procedure ShowExplorerMenuGuideIfNeeded;
var
  Params, GuidePath, GuideText: String;
  Code: Integer;
  Lines: TArrayOfString;
  I: Integer;
begin
  GuidePath := ExpandConstant('{tmp}\flix-explorer-guide.txt');
  Params := '--setup-explorer-menu-guide' + FlixRootsArgs + ' --guide-out "' + GuidePath + '"';
  if ActiveLanguage = 'english' then
    Params := Params + ' --guide-culture en'
  else
    Params := Params + ' --guide-culture it';
  if Exec(ExpandConstant('{app}\Flix.exe'), Params, ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Code) then
  begin
    if (Code = 0) and FileExists(GuidePath) then
    begin
      if LoadStringsFromFile(GuidePath, Lines) then
      begin
        GuideText := '';
        for I := 0 to GetArrayLength(Lines) - 1 do
        begin
          if GuideText = '' then
            GuideText := Lines[I]
          else
            GuideText := GuideText + #13#10 + Lines[I];
        end;
        if (Length(GuideText) > 0) and (not WizardSilent) then
          SuppressibleMsgBox(GuideText, mbInformation, MB_OK, IDOK);
      end;
      Params := '--setup-explorer-menu-guide' + FlixRootsArgs + ' --dismiss';
      Exec(ExpandConstant('{app}\Flix.exe'), Params, ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Code);
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Params: String;
  Code: Integer;
begin
  Result := '';
  NeedsRestart := False;
  Result := VerifyUninstallKeyOrError;
  if Result <> '' then
  begin
    WriteInnoDiag('prepare-to-install', 'uninstall-key=' + UninstallKeyPath);
    Exit;
  end;
  WriteInnoDiag('prepare-to-install', 'uninstall-key=' + UninstallKeyPath);
  if '{#MyDistributionSha}' = '' then
  begin
    Result := 'Manifesto di distribuzione FLIX non vincolato.';
    Exit;
  end;
  ExtractTemporaryFile('distribution-manifest.json');
  ExtractTemporaryFile('Open-FlixInstallerTransaction.ps1');
  ExtractTemporaryFile('FlixSparsePackageState.ps1');
  ForceDirectories(ExpandConstant('{localappdata}\Flix\installer-transaction'));
  Params := '-NoProfile -ExecutionPolicy RemoteSigned -File "' + ExpandConstant('{tmp}\Open-FlixInstallerTransaction.ps1') +
    '" -PayloadRoot "' + ExpandConstant('{app}') +
    '" -UserDataRoot "' + ExpandConstant('{localappdata}\Flix') +
    '" -DistributionManifest "' + ExpandConstant('{tmp}\distribution-manifest.json') +
    '" -ExpectedDistributionSha "{#MyDistributionSha}"' +
    ' -UninstallRegistryKey "' + UninstallKeyPath + '"';
  if not Exec(PowerShellExe, Params, ExpandConstant('{tmp}'), SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
  begin
    WriteInnoDiag('txn-begin', 'rc=' + IntToStr(Code));
    Result := 'Apertura transazione FLIX non riuscita (txn-begin). Nessun file è stato copiato.';
  end;
end;

procedure InitializeWizard();
begin
  AttachInstallerCopyright;
  CreateReadyInstallSummary;
end;

procedure InitializeUninstallProgressForm();
begin
  AttachUninstallCopyright;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpReady then
    RefreshReadyInstallPath;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Params: String;
  Code: Integer;
  KeyErr: String;
begin
  if CurStep = ssPostInstall then
  begin
    if InstallFailed then
      Exit;
    KeyErr := VerifyUninstallKeyOrError;
    if KeyErr <> '' then
    begin
      if not RollbackFromHost('uninstall-key-assert') then
        FailSetup('uninstall-key-assert-rollback', 'Identificativo uninstall non canonico e rollback incompleto. I dati di recupero sono conservati.', 55)
      else if CompareText(ReadRollbackVerdict, 'ROLLED_BACK') <> 0 then
        FailSetup('uninstall-key-assert-unverified', 'Rollback senza verdict globale. Exit 44 non emesso.', 55)
      else
        FailSetup('uninstall-key-assert', KeyErr, 44);
      Exit;
    end;
    WriteInnoDiag('post-install', 'uninstall-key=' + UninstallKeyPath);
    ForceDirectories(ExpandConstant('{localappdata}\Flix\installer-transaction'));
    ForceDirectories(ExpandConstant('{app}\scripts'));
    Params := '--setup-installer-txn-seal' + FlixRootsArgs + ' --uninstall-key "' + UninstallKeyPath + '"';
    if not RunChild('txn-seal', ExpandConstant('{app}\Flix.exe'), Params, ExpandConstant('{app}'), Code) then
    begin
      if not RollbackFromHost('txn-seal') then
        FailSetup('txn-seal-rollback', 'Sigillo della transazione non riuscito e rollback incompleto. I dati di recupero sono conservati.', 54)
      else if CompareText(ReadRollbackVerdict, 'ROLLED_BACK') <> 0 then
        FailSetup('txn-seal-unverified', 'Rollback senza verdict globale. Exit 44 non emesso.', 55)
      else
        FailSetup('txn-seal', 'Sigillo della transazione FLIX non riuscito. Il rollback dei file copiati è stato verificato.', 44);
    end;
    if InstallFailed then
      Exit;
    Params := '--setup-configure' + FlixRootsArgs;
    if not RunChild('configure', ExpandConstant('{app}\Flix.exe'), Params, ExpandConstant('{app}'), Code) then
    begin
      if not RollbackFromHost('configure') then
        FailSetup('configure-rollback', 'Configurazione FLIX non completata e rollback incompleto. I dati di recupero sono conservati.', 51)
      else if CompareText(ReadRollbackVerdict, 'ROLLED_BACK') <> 0 then
        FailSetup('configure-rollback-unverified', 'Rollback file non accompagnato da verdict globale. Exit 41 non emesso.', 55)
      else
        FailSetup('configure', 'Configurazione FLIX non completata. Il rollback è stato verificato.', 41);
    end;
    if InstallFailed then
      Exit;
    Params := '-NoProfile -ExecutionPolicy RemoteSigned -File "' + ExpandConstant('{app}\scripts\Register-FlixSparsePackage.ps1') +
      '" -SparseMsix "' + ExpandConstant('{app}\packages\{#MySparsePackage}') +
      '" -ExternalRoot "' + ExpandConstant('{app}') + '"';
    if not RunChild('sparse-register', ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Params, ExpandConstant('{app}'), Code) then
    begin
      if not RollbackFromHost('sparse-register') then
        FailSetup('sparse-rollback', 'Registrazione pacchetto sparse non completata e rollback incompleto. I dati di recupero sono conservati.', 52)
      else if CompareText(ReadRollbackVerdict, 'ROLLED_BACK') <> 0 then
        FailSetup('sparse-rollback-unverified', 'Rollback senza verdict globale. Exit 42 non emesso.', 55)
      else
        FailSetup('sparse-register', 'Registrazione pacchetto sparse non completata. Sparse pre-transazione preservato o ripristinato e file verificati.', 42);
    end;
    if InstallFailed then
      Exit;
    Params := '--setup-installer-txn-commit' + FlixRootsArgs;
    if not RunChild('txn-commit', ExpandConstant('{app}\Flix.exe'), Params, ExpandConstant('{app}'), Code) then
    begin
      if Code = 4 then
      begin
        FailSetup('txn-commit-cleanup', 'Commit persistito ma cleanup incompleto. Nessun rollback. I dati di recupero restano per completare la pulizia.', 45);
      end
      else if Code = 5 then
      begin
        FailSetup('txn-commit-recovery', 'Persistenza del commit ambigua o recovery richiesto. Nessun rollback automatico. I dati di recupero sono conservati.', 55);
      end
      else
      begin
        if not RollbackFromHost('txn-commit') then
          FailSetup('txn-commit-rollback', 'Finalizzazione transazione non completata e rollback incompleto. I dati di recupero sono conservati.', 53)
        else if CompareText(ReadRollbackVerdict, 'ROLLED_BACK') <> 0 then
          FailSetup('txn-commit-rollback-unverified', 'Rollback senza verdict globale. Exit 43 non emesso.', 55)
        else
          FailSetup('txn-commit', 'Finalizzazione transazione installazione FLIX non completata. Sparse e file ripristinati e verificati.', 43);
      end;
    end;
    Exit;
  end;
  if CurStep = ssDone then
  begin
    if InstallFailed then
      Exit;
    ShowExplorerMenuGuideIfNeeded;
  end;
end;

function InitializeUninstall(): Boolean;
var
  ParamVal: String;
begin
  RemoveUserData := False;
  ParamVal := ExpandConstant('{param:FLIXREMOVEUSERDATA|}');
  if UninstallSilent and (CompareText(ParamVal, 'YES') = 0) then
    RemoveUserData := True
  else if not UninstallSilent then
    RemoveUserData := SuppressibleMsgBox('Rimuovere anche dati applicativi e motori acquisiti di proprietà FLIX?', mbConfirmation, MB_YESNO, IDNO) = IDYES;
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Params: String;
  Code: Integer;
  HostDest: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    if RemoveUserData then
      WriteInnoDiag('uninstall', 'start RemoveUserData=true')
    else
      WriteInnoDiag('uninstall', 'start RemoveUserData=false');
    ExtractTemporaryFile('Copy-FlixTxnHost.ps1');
    HostDest := ExpandConstant('{localappdata}\Flix\installer-transaction\recovery-host');
    Params := '-NoProfile -ExecutionPolicy RemoteSigned -File "' + ExpandConstant('{tmp}\Copy-FlixTxnHost.ps1') +
      '" -Source "' + ExpandConstant('{app}') + '" -Destination "' + HostDest +
      '" -UserDataRoot "' + ExpandConstant('{localappdata}\Flix') + '"';
    if not Exec(PowerShellExe, Params, ExpandConstant('{tmp}'), SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
    begin
      NotifyUninstall('Host di recovery disinstallazione non disponibile. Disinstallazione interrotta.');
      Abort;
    end;
    Params := '--setup-uninstall --defer-payload-file-removal' + FlixRootsArgs;
    if RemoveUserData then
      Params := Params + ' --remove-owned-user-data --remove-logs --remove-preferences';
    if not RunChild('uninstall-prepare', ExpandConstant('{app}\Flix.exe'), Params, ExpandConstant('{app}'), Code) then
    begin
      NotifyUninstall('Preparazione disinstallazione FLIX non completata (codice ' + IntToStr(Code) + '). Installazione e registrazione sparse conservate.');
      Abort;
    end;
    Params := '-NoProfile -ExecutionPolicy RemoteSigned -File "' + ExpandConstant('{app}\scripts\Unregister-FlixSparsePackage.ps1') +
      '" -SparseMsix "' + ExpandConstant('{app}\packages\{#MySparsePackage}') +
      '" -ExternalRoot "' + ExpandConstant('{app}') +
      '" -UserDataRoot "' + ExpandConstant('{localappdata}\Flix') + '"';
    if not RunChild('sparse-unregister', ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Params, ExpandConstant('{app}'), Code) then
    begin
      Params := '--setup-uninstall-prepare-restore' + FlixRootsArgs;
      RunChild('uninstall-prepare-restore', ExpandConstant('{app}\Flix.exe'), Params, ExpandConstant('{app}'), Code);
      NotifyUninstall('Rimozione pacchetto sparse non completata. Integrazione e ownership sono state ripristinate se possibile. Disinstallazione interrotta.');
      Abort;
    end;
    Params := '--setup-installer-txn-uninstall-commit' + FlixRootsArgs;
    if not RunChild('uninstall-commit', ExpandConstant('{app}\Flix.exe'), Params, ExpandConstant('{app}'), Code) then
    begin
      Params := '-NoProfile -ExecutionPolicy RemoteSigned -File "' + ExpandConstant('{app}\scripts\Unregister-FlixSparsePackage.ps1') +
        '" -RestoreFromTransaction -SparseMsix "' + ExpandConstant('{app}\packages\{#MySparsePackage}') +
        '" -ExternalRoot "' + ExpandConstant('{app}') +
        '" -UserDataRoot "' + ExpandConstant('{localappdata}\Flix') + '"';
      RunChild('sparse-rollback', ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Params, ExpandConstant('{app}'), Code);
      Params := '--setup-uninstall-prepare-restore' + FlixRootsArgs;
      RunChild('uninstall-prepare-restore', ExpandConstant('{app}\Flix.exe'), Params, ExpandConstant('{app}'), Code);
      NotifyUninstall('Punto di non ritorno disinstallazione non persistito. Sparse e preparazione ripristinati se possibile. Disinstallazione interrotta.');
      Abort;
    end;
    Params := '--setup-prune-uninstall-residuals' + FlixRootsArgs;
    HostDest := ExpandConstant('{localappdata}\Flix\installer-transaction\recovery-host\Flix.exe');
    if FileExists(HostDest) then
      RunChild('uninstall-prune-early', HostDest, Params, ExtractFilePath(HostDest), Code);
    Exit;
  end;
  if CurUninstallStep = usPostUninstall then
  begin
    Params := '--setup-prune-uninstall-residuals' + FlixRootsArgs;
    HostDest := ExpandConstant('{localappdata}\Flix\installer-transaction\recovery-host\Flix.exe');
    if not FileExists(HostDest) then
      HostDest := ExpandConstant('{app}\Flix.exe');
    if not RunChild('uninstall-prune', HostDest, Params, ExtractFilePath(HostDest), Code) then
    begin
      WriteInnoDiag('uninstall-prune', 'cleanup incompleto rc=' + IntToStr(Code) + ' abort-non-usato');
      NotifyUninstall('Cleanup disinstallazione incompleto. Lo stato recuperabile è il journal, non il codice di uscita del disinstaller.');
    end;
  end;
end;

procedure DeinitializeSetup();
begin
end;