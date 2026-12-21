; FLIX installer per utente (no elevazione). Payload self-contained + MSIX sparse desktop5.
; Compilare da installer-staging dopo Package-ShipSelfContained.ps1
#define MyAppName "FLIX"
#define MyAppVersion "1.0.2.0"
#define MyAppPublisher "FLIX"
#define FlixInnoAppGuid "B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C"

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
OutputBaseFilename=FLIX-Setup
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\Flix.exe

[Files]
Source: "payload\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion
Source: "packages\*.msix"; DestDir: "{app}\packages"; Flags: ignoreversion

[Run]
Filename: "{app}\Flix.exe"; Parameters: "--setup-install --source-payload ""{app}"""; StatusMsg: "Configurazione FLIX..."; Flags: waituntilterminated

[Code]
var RemoveUserData: Boolean;

function InitializeUninstall(): Boolean;
begin
  RemoveUserData := SuppressibleMsgBox('Rimuovere anche dati applicativi e motori acquisiti di proprietà FLIX?', mbConfirmation, MB_YESNO, IDNO) = IDYES;
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Params: String;
  ResultCode: Integer;
begin
  if CurUninstallStep <> usUninstall then
    Exit;
  Params := '--setup-uninstall --source-payload "' + ExpandConstant('{app}') + '"';
  if RemoveUserData then
    Params := Params + ' --remove-owned-user-data';
  if not Exec(ExpandConstant('{app}\Flix.exe'), Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) or (ResultCode <> 0) then
    MsgBox('Disinstallazione FLIX non completata (codice ' + IntToStr(ResultCode) + '). I file del pacchetto non verranno rimossi.', mbError, MB_OK)
  else
    ; // Inno procede con la rimozione dei file confezionati.
end;