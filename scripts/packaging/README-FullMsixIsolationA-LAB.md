# Full MSIX Isolation A (LAB)

Script per packaging Full MSIX con profilo **Isolation A** e identità LAB `Flix.FullMsix.IsolationA.Lab219`.

## Prerequisiti

- Windows SDK (`makeappx`, `signtool` in `Program Files (x86)\Windows Kits\10\bin\<versione>\x64`)
- .NET SDK per `dotnet publish` (solo se si usa `-Publish`)
- `native\build\FlixShellModern06A.dll` presente in locale (non tracciata da Git)
- Certificato LAB nel store personale (thumbprint configurato in `Sign-FullMsixIsolationA.ps1`) per la firma
- Gli 11 PNG in `scripts/packaging/msix-layout-desktop5/Assets/` (copiati in sola lettura nel payload; nessuna sync/branding sul layout desktop5)

## Flusso tipico (tutto sotto `LabRoot`, mai nel repository)

```powershell
$lab = Join-Path $env:USERPROFILE "Documents\Flip-Lab\FLIX-FULL-MSIX-$(Get-Date -Format 'yyyyMMdd-HHmmss')"

# 1) Build non firmato (payload + mapping + MakeAppx pack /v /f)
.\scripts\packaging\Build-FullMsixIsolationA.ps1 -LabRoot $lab -Publish

# 2) Firma LAB
.\scripts\packaging\Sign-FullMsixIsolationA.ps1 -LabRoot $lab

# 3) Bundle per VM di collaudo
.\scripts\packaging\New-FullMsixIsolationABundle.ps1 -LabRoot $lab -CertificatePath '<percorso-al-cer-lab>'
```

In alternativa a `-Publish`, passare un payload già pronto con `-PayloadRoot`.

## Validazione manifest (sola lettura)

```powershell
.\scripts\packaging\Validate-FullMsixIsolationAManifest.ps1 `
  -ManifestPath .\scripts\packaging\msix-layout-fullmsix-isolation-a\AppxManifest.xml
```

Il layout nel repository non include mapping né `.msix`; mapping e pacchetti restano solo nel laboratorio.