#requires -Version 5.1
param(
    [string]$Baseline = $(Join-Path $env:USERPROFILE 'Documents\Flip-Lab\FLIX-MF03-INSTFIX-20261209122007')
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$ts = Get-Date -Format 'yyyyMMddHHmmss'
$lab = Join-Path $env:USERPROFILE "Documents\Flip-Lab\FLIX-MF03-INSTFIX-$ts"
New-Item -ItemType Directory -Path $lab,(Join-Path $lab 'backup'),(Join-Path $lab 'evidence'),(Join-Path $lab 'output'),(Join-Path $lab 'packages') -Force | Out-Null
$sparseShaBaseline = @{
    '1.0.5.0' = 'C6A95A7B7ECEF61EED1BF9EC0F27A409DA1E653A9FD19AD8A0179513789A7BC7'
    '1.0.6.0' = '4686827B5388EA4231F6CFCE442648589193B09E22317912F2C6E5E205CE9B8A'
}
if (Test-Path -LiteralPath $Baseline) {
    Get-ChildItem -LiteralPath (Join-Path $Baseline 'packages') -Filter '*.msix' -File | Copy-Item -Destination (Join-Path $lab 'packages') -Force
    Copy-Item -LiteralPath (Join-Path $Baseline 'build-ship-installer') -Destination (Join-Path $lab 'build-ship-installer') -Recurse -Force
    Get-ChildItem -LiteralPath (Join-Path $Baseline 'output') -Filter 'FLIX-Setup-LAB-1.0.*.exe' | Copy-Item -Destination (Join-Path $lab 'backup') -Force
    Get-ChildItem -LiteralPath (Join-Path $Baseline 'backup') -Filter 'FLIX-Setup-LAB-1.0.*.exe' -ErrorAction SilentlyContinue |
        Copy-Item -Destination (Join-Path $lab 'backup') -Force -ErrorAction SilentlyContinue
    Copy-Item -LiteralPath (Join-Path $Baseline 'bundle-vm') -Destination (Join-Path $lab 'backup\bundle-vm-baseline') -Recurse -Force -ErrorAction SilentlyContinue
}
foreach ($ver in $sparseShaBaseline.Keys) {
    $p = Join-Path $lab "packages\Flix.ShellModern.Candidate.06C_${ver}_neutral_desktop5_sparse.msix"
    if (-not (Test-Path -LiteralPath $p)) { continue }
    $h = (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash
    if ($h -ne $sparseShaBaseline[$ver]) { throw "Hash sparse baseline $ver non conforme: $h" }
}
$nativeCompile = Join-Path $repo 'native\build\compile.ps1'
if (Test-Path -LiteralPath $nativeCompile) {
    & $nativeCompile
    if ($LASTEXITCODE -ne 0) { throw 'Compilazione COM shell fallita.' }
    Copy-Item -LiteralPath (Join-Path $repo 'native\build-out\FlixShellModern06A.dll') -Destination (Join-Path $repo 'native\build\FlixShellModern06A.dll') -Force
}
$defectiveExe = Join-Path $lab 'build-ship-installer\Flix.exe'
Copy-Item -LiteralPath $defectiveExe -Destination (Join-Path $lab 'backup\Flix-defective-sxs.exe') -Force
$negOk = $false
try {
    & (Join-Path $PSScriptRoot 'Test-PeActCtxManifest.ps1') -FlixExe $defectiveExe `
        -EvidencePath (Join-Path $lab 'evidence\actctx-defective-pe.json') -Mode 'expectFailure'
    $negOk = $true
}
catch {
    $detail = Get-Content -LiteralPath (Join-Path $lab 'evidence\actctx-defective-pe.json') -Raw -ErrorAction SilentlyContinue | ConvertFrom-Json
    [pscustomobject]@{ gate = 'actctx-negative'; pass = $false; note = $detail.limitationNote; error = $_.Exception.Message } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $lab 'evidence\actctx-negative-gate.json') -Encoding UTF8
}
if ($negOk) {
    [pscustomobject]@{ gate = 'actctx-negative'; pass = $true } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $lab 'evidence\actctx-negative-gate.json') -Encoding UTF8
}
& (Join-Path $PSScriptRoot 'Package-ShipSelfContained.ps1') -LabRoot $lab -EmbedPeMsixIdentity `
    -ComDll (Join-Path $repo 'native\build\FlixShellModern06A.dll') | Out-Null
& (Join-Path $PSScriptRoot 'Package-LabSelfContained.ps1') -LabRoot $lab -EmbedPeMsixIdentity `
    -ComDll (Join-Path $repo 'native\build\FlixShellModern06A.dll') | Out-Null
& (Join-Path $PSScriptRoot 'Verify-ShipPayloadIntegrity.ps1') -PayloadRoot (Join-Path $lab 'build-ship-installer') -EvidencePath (Join-Path $lab 'evidence\payload-integrity.json') | Out-Null
& (Join-Path $PSScriptRoot 'Verify-ShipPayloadIntegrity.ps1') -PayloadRoot (Join-Path $lab 'build-lab-installer') -EvidencePath (Join-Path $lab 'evidence\payload-integrity-lab.json') | Out-Null
& (Join-Path $repo 'scripts\packaging\Build-MsixAppIcons.ps1') | Out-Null
foreach ($sparseVer in @('1.0.7.0', '1.0.8.0')) {
    $sparsePath = Join-Path $lab "packages\Flix.ShellModern.Candidate.06C_${sparseVer}_neutral_desktop5_sparse.msix"
    if (Test-Path -LiteralPath $sparsePath) { continue }
    & (Join-Path $repo 'scripts\packaging\Build-MsixSparseDesktop5.ps1') -LabRoot $lab -PackageVersion $sparseVer | Out-Null
    try { & (Join-Path $PSScriptRoot 'Sign-SparseMsixLab.ps1') -MsixPath $sparsePath | Out-Null }
    catch {
        [pscustomobject]@{ sparse = $sparseVer; signed = $false; note = $_.Exception.Message } |
            ConvertTo-Json | Add-Content (Join-Path $lab 'evidence\sparse-sign-staging.jsonl')
    }
}
$sparseGate = Join-Path $lab 'packages\Flix.ShellModern.Candidate.06C_1.0.5.0_neutral_desktop5_sparse.msix'
if (-not (Test-Path -LiteralPath $sparseGate)) {
    $sparseGate = Join-Path $lab 'packages\Flix.ShellModern.Candidate.06C_1.0.7.0_neutral_desktop5_sparse.msix'
}
& (Join-Path $repo 'scripts\packaging\Verify-SparseExternalAssets.ps1') -PayloadRoot (Join-Path $lab 'build-ship-installer') -SparseMsix $sparseGate -EvidencePath (Join-Path $lab 'evidence\sparse-external-assets-gate.json') | Out-Null
. (Join-Path $PSScriptRoot 'Get-InnoSetupCompiler.ps1')
$iscc = Get-InnoSetupCompiler
if (-not $iscc) { throw 'ISCC assente' }
$ship = Join-Path $lab 'build-ship-installer'
$labPayload = Join-Path $lab 'build-lab-installer'
$bundle = Join-Path $lab 'bundle-vm'
New-Item -ItemType Directory -Path $bundle -Force | Out-Null
$sparseVer = '1.0.8.0'
$sparse = Join-Path $lab "packages\Flix.ShellModern.Candidate.06C_${sparseVer}_neutral_desktop5_sparse.msix"
if (-not (Test-Path -LiteralPath $sparse)) { throw "Sparse assente: $sparse" }
$sparseHashExpected = $null
if ($Baseline -and (Test-Path -LiteralPath (Join-Path $Baseline 'bundle-vm\MANIFEST-SHA256-bundle-vm.txt'))) {
    $baselineManifest = Get-Content -LiteralPath (Join-Path $Baseline 'bundle-vm\MANIFEST-SHA256-bundle-vm.txt')
    $sparseLeaf = Split-Path -Leaf $sparse
    $mLine = $baselineManifest | Where-Object { $_ -match ('(?i)SHA256\s+' + [regex]::Escape($sparseLeaf)) } | Select-Object -First 1
    if ($mLine) { $sparseHashExpected = ($mLine -split '\s+')[-1] }
}
if ($sparseHashExpected) {
    $actualSparse = (Get-FileHash -LiteralPath $sparse -Algorithm SHA256).Hash
    if ($actualSparse -ne $sparseHashExpected) { throw "Hash sparse 1.0.8.0 non conforme alla baseline: $actualSparse" }
}
$sig = Get-AuthenticodeSignature -LiteralPath $sparse
$authThumb = '16B8325FB634A9C5F497E7159531B8EED4CB3239'
$sigOk = ($sig.Status -eq 'Valid')
if (-not $sigOk -and $sig.Status -eq 'UnknownError' -and $sig.SignerCertificate -and ($sig.SignerCertificate.Thumbprint -eq $authThumb)) {
    $sigOk = $true
    [pscustomobject]@{ sparseSignature = $sig.Status; note = 'Catena LAB non trusted su host di build; verificare Valid su VM.' } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $lab 'evidence\sparse-signature-build-host.json') -Encoding UTF8
}
if (-not $sigOk) { throw "Firma sparse non accettabile: $($sig.Status)" }
if (-not $sig.SignerCertificate -or $sig.SignerCertificate.Thumbprint -ne $authThumb) {
    throw "Thumbprint sparse non autorizzato: $($sig.SignerCertificate.Thumbprint)"
}
& (Join-Path $repo 'scripts\packaging\Validate-SparseMsixManifest.ps1') -MsixPath $sparse -EvidencePath (Join-Path $lab "evidence\sparse-msix-packaged-$sparseVer.json") | Out-Null
$manifestLines = New-Object System.Collections.Generic.List[string]
function Invoke-FlixInnoStage {
    param(
        [string]$SetupVersion,
        [string]$PayloadRoot,
        [string]$OutputBaseName,
        [string]$Category
    )
    $staging = Join-Path $lab "installer-staging-$SetupVersion-$Category"
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
    New-Item -ItemType Directory -Path (Join-Path $staging 'packages') -Force | Out-Null
    Copy-Item -LiteralPath $PayloadRoot -Destination (Join-Path $staging 'payload') -Recurse -Force
    Copy-Item -LiteralPath $sparse -Destination (Join-Path $staging 'packages') -Force
    $scriptDest = Join-Path $staging 'payload\scripts'
    New-Item -ItemType Directory -Path $scriptDest -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Register-FlixSparsePackage.ps1'),(Join-Path $PSScriptRoot 'Unregister-FlixSparsePackage.ps1') -Destination $scriptDest -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FLIX-Setup-LAB.iss') -Destination $staging -Force
    & (Join-Path $PSScriptRoot 'Prepare-InstallerBranding.ps1') -OutputDir (Join-Path $staging 'branding') | Out-Null
    & (Join-Path $repo 'scripts\packaging\Verify-SparseExternalAssets.ps1') -PayloadRoot (Join-Path $staging 'payload') -SparseMsix $sparse -EvidencePath (Join-Path $lab "evidence\sparse-external-assets-$SetupVersion-$Category.json") | Out-Null
    $pkgName = Split-Path -Leaf $sparse
    Push-Location $staging
    try {
        & $iscc "/DMyAppVersion=$SetupVersion" "/DMySparsePackage=$pkgName" "/DMyOutputBaseFilename=$OutputBaseName" "/O$lab\output" "/F$OutputBaseName" 'FLIX-Setup-LAB.iss'
        if ($LASTEXITCODE -ne 0) { throw "ISCC $SetupVersion $Category" }
    }
    finally { Pop-Location }
    $setupExe = Join-Path $lab "output\$OutputBaseName.exe"
    [pscustomobject]@{
        setup = $SetupVersion; category = $Category; sparsePackage = $pkgName
        payloadFlixDllSha256 = (Get-FileHash -LiteralPath (Join-Path $PayloadRoot 'Flix.dll') -Algorithm SHA256).Hash
        setupExeSha256 = (Get-FileHash -LiteralPath $setupExe -Algorithm SHA256).Hash
    } | ConvertTo-Json | Add-Content (Join-Path $lab 'evidence\version-map.jsonl')
    return $setupExe
}
Invoke-FlixInnoStage -SetupVersion '1.0.19.0' -PayloadRoot $ship -OutputBaseName 'FLIX-Setup-1.0.19.0-x64' -Category 'SHIP' | Out-Null
Invoke-FlixInnoStage -SetupVersion '1.0.19.0' -PayloadRoot $labPayload -OutputBaseName 'FLIX-Setup-LAB-1.0.19.0-x64' -Category 'LAB-FAULT' | Out-Null
Invoke-FlixInnoStage -SetupVersion '1.0.20.0' -PayloadRoot $labPayload -OutputBaseName 'FLIX-Setup-LAB-1.0.20.0-x64' -Category 'LAB-FAULT' | Out-Null
$artifactList = @(
    (Join-Path $lab 'output\FLIX-Setup-1.0.19.0-x64.exe'),
    (Join-Path $lab 'output\FLIX-Setup-LAB-1.0.19.0-x64.exe'),
    (Join-Path $lab 'output\FLIX-Setup-LAB-1.0.20.0-x64.exe'),
    $sparse
)
foreach ($f in $artifactList) {
    if (-not (Test-Path -LiteralPath $f)) { throw "Artefatto build assente: $f" }
    Copy-Item -LiteralPath $f -Destination $bundle -Force
    $manifestLines.Add('SHA256 ' + (Split-Path -Leaf $f) + ' ' + (Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash)
}
$unsigned = $sparse -replace '\.msix$', '.unsigned.msix'
if (Test-Path -LiteralPath $unsigned) {
    Copy-Item -LiteralPath $unsigned -Destination $bundle -Force
    $manifestLines.Add('SHA256 ' + (Split-Path -Leaf $unsigned) + ' ' + (Get-FileHash -LiteralPath $unsigned -Algorithm SHA256).Hash)
}
& (Join-Path $PSScriptRoot 'Write-LabShipIsolationEvidence.ps1') -LabRoot $lab -BundleDir $bundle | Out-Null
$manifestLines.Add('SHA256 Flix-SHIP.dll ' + (Get-FileHash -LiteralPath (Join-Path $ship 'Flix.dll') -Algorithm SHA256).Hash)
$manifestLines.Add('SHA256 Flix-LAB.dll ' + (Get-FileHash -LiteralPath (Join-Path $labPayload 'Flix.dll') -Algorithm SHA256).Hash)
$manifestLines.Add('SHA256 Flix-SHIP.exe ' + (Get-FileHash -LiteralPath (Join-Path $ship 'Flix.exe') -Algorithm SHA256).Hash)
$manifestLines.Add('SHA256 Flix-LAB.exe ' + (Get-FileHash -LiteralPath (Join-Path $labPayload 'Flix.exe') -Algorithm SHA256).Hash)
$manifestLines | Set-Content -LiteralPath (Join-Path $bundle 'MANIFEST-SHA256-bundle-vm.txt') -Encoding UTF8
$baselineTag = Split-Path -Leaf $lab
Set-Content -LiteralPath (Join-Path $bundle 'BASELINE-MF03.txt') -Value $baselineTag -Encoding ASCII
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Test-FlixInstallerLab.ps1'),(Join-Path $PSScriptRoot 'Test-FlixInstallerRollbackVm.ps1'),(Join-Path $PSScriptRoot 'COLLADO-VM-MF03.md') -Destination $bundle -Force
if (Test-Path -LiteralPath (Join-Path $Baseline 'bundle-vm\authorized-vm-snapshot.txt')) {
    Copy-Item -LiteralPath (Join-Path $Baseline 'bundle-vm\authorized-vm-snapshot.txt') -Destination $bundle -Force
}
$ux01 = @'
# UX-01 — Taskbar vs installer (limite documentato)

Percorsi icona verificati nel sorgente:
- Installer Inno: `branding\flix-installer.ico` → risorsa Win32/Wizard (mostra F corretta).
- Finestra conversione: `LoadHeaderLogo()` → `flix-parent.ico` nel payload (fusi WPF).
- Taskbar: `TryLoadTaskbarIconFromPng()` → `Assets\Square44x44Logo.targetsize-32_altform-unplated.png` (asset MSIX externali).

L''identità AUMID deriva dal manifest MSIX sparse (`Flix.ShellModern.Candidate.06C`); Windows applica il backplate accentato alle icone UWP/sparse sulla taskbar quando manca un asset unplated accettato per la densità effettiva — comportamento diverso dall''ICO wizard nativo Inno.

Senza evidenza su VM che un qualificatore MSIX mancante sia l''unica causa (e senza cache purge/hack), nessuna ulteriore modifica asset in questo intervento.
'@
Set-Content -LiteralPath (Join-Path $bundle 'UX-01-TASKBAR-LIMIT.md') -Value $ux01 -Encoding UTF8
& (Join-Path $PSScriptRoot 'Invoke-FlixShipSmokeTest.ps1') -FlixExe (Join-Path $ship 'Flix.exe') -EvidenceDir (Join-Path $lab 'evidence') | Out-Null
Copy-Item -LiteralPath (Join-Path $repo 'scripts\installer\Write-PeApplicationManifest.ps1'),(Join-Path $PSScriptRoot 'Stage-SparseSignAndInno.ps1'),(Join-Path $PSScriptRoot 'Verify-PeEmbeddedManifest.ps1'),(Join-Path $PSScriptRoot 'Test-PeActCtxManifest.ps1') -Destination (Join-Path $lab 'evidence') -Force
Write-Output "LAB=$lab"
Write-Output "BUNDLE=$bundle"