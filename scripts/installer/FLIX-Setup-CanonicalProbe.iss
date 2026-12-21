; Artefatto minimale VM — verifica runtime identificativo canonico senza payload né registro.
#ifndef MyOutputBaseFilename
#define MyOutputBaseFilename "FLIX-Setup-CanonicalProbe"
#endif
#define MyAppName "FLIX Canonical Probe"
#define MyAppPublisher "FLIX-LAB"
#define FlixInnoAppGuid "B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C"
#define FlixCanonicalUninstallKey "Software\Microsoft\Windows\CurrentVersion\Uninstall\{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}_is1"

[Setup]
AppId={{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}
AppName={#MyAppName}
AppVersion=1.0.0.0
AppPublisher={#MyAppPublisher}
PrivilegesRequired=lowest
CreateAppDir=no
Uninstallable=no
DisableProgramGroupPage=yes
DisableDirPage=yes
DisableReadyPage=yes
DisableFinishedPage=no
Compression=none
SolidCompression=no
OutputBaseFilename={#MyOutputBaseFilename}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
SetupLogging=yes

[Languages]
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"

[Code]
{ Limite probe: InnoCompiledAppIdValue ricostruisce un valore Pascal dal GUID preprocessato.
  Non legge la direttiva AppId compilata nell'identità uninstall dell'installer.
  La direttiva AppId letterale è verificata dal preprocessore ISCC /E. }
#include "FlixInstallerUninstallKeyAssert.inc"

var ProbeExitCode: Integer;

function InitializeSetup(): Boolean;
begin
  ProbeExitCode := 0;
  Result := True;
end;

function GetCustomSetupExitCode: Integer;
begin
  Result := ProbeExitCode;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  KeyErr, ActualAppId, ExpectedAppId, ActualUninstallKey, ExpectedUninstallKey, VerifyOk, VerifyError: String;
begin
  if CurStep <> ssInstall then
    Exit;
  KeyErr := VerifyUninstallKeyOrError;
  ActualAppId := InnoCompiledAppIdValue;
  ExpectedAppId := ExpectedInnoAppIdValue;
  ActualUninstallKey := UninstallKeyPath;
  ExpectedUninstallKey := ExpectedCanonicalUninstallKeyPath;
  if KeyErr = '' then
  begin
    VerifyOk := 'True';
    VerifyError := '';
  end
  else
  begin
    VerifyOk := 'False';
    VerifyError := KeyErr;
    ProbeExitCode := 2;
  end;
  Log('ActualAppId=' + ActualAppId);
  Log('ExpectedAppId=' + ExpectedAppId);
  Log('ActualUninstallKey=' + ActualUninstallKey);
  Log('ExpectedUninstallKey=' + ExpectedUninstallKey);
  Log('VerifyOk=' + VerifyOk);
  Log('VerifyError=' + VerifyError);
  if not WizardSilent then
    MsgBox(
      'ActualAppId=' + ActualAppId + #13#10 +
      'ExpectedAppId=' + ExpectedAppId + #13#10 +
      'ActualUninstallKey=' + ActualUninstallKey + #13#10 +
      'ExpectedUninstallKey=' + ExpectedUninstallKey + #13#10 +
      'VerifyOk=' + VerifyOk + #13#10 +
      'VerifyError=' + VerifyError + #13#10 +
      'Log: usare /LOG=%%TEMP%%\flix-canonical-probe.log',
      mbInformation, MB_OK);
end;