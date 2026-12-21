const
  FlixInnoAppGuidLiteral = 'B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C';

function ExpectedCanonicalUninstallKeyPath: String;
begin
  Result := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{' +
    FlixInnoAppGuidLiteral + '}_is1';
end;

function UninstallKeyPath: String;
begin
  Result := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{' +
    '{#FlixInnoAppGuid}' + '}_is1';
end;

function InnoCompiledAppIdValue: String;
begin
  (* Ricostruzione Pascal del GUID; non e' la lettura della direttiva AppId. *)
  Result := '{' + '{#FlixInnoAppGuid}' + '}';
end;

function ExpectedInnoAppIdValue: String;
begin
  Result := '{' + FlixInnoAppGuidLiteral + '}';
end;

function VerifyUninstallKeyOrError: String;
var
  ActualPath, ExpectedPath, ActualAppId, ExpectedAppId: String;
begin
  ExpectedPath := ExpectedCanonicalUninstallKeyPath;
  ActualPath := UninstallKeyPath;
  ExpectedAppId := ExpectedInnoAppIdValue;
  ActualAppId := InnoCompiledAppIdValue;
  if CompareText(ActualAppId, ExpectedAppId) <> 0 then
    Result := 'AppId Inno non canonico (atteso=' + ExpectedAppId + ', effettivo=' + ActualAppId + ').'
  else if CompareText(ActualPath, ExpectedPath) <> 0 then
    Result := 'Identificativo uninstall non canonico (atteso=' + ExpectedPath + ', effettivo=' + ActualPath + ').'
  else
    Result := '';
end;