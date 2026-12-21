#requires -Version 5.1
param(
    [string]$LabRoot = $(Join-Path (Join-Path $env:USERPROFILE 'Documents\Flip-Lab') ('FLIX-MF03-TRANSACTIONGATEFIX-' + (Get-Date -Format 'yyyyMMddHHmmss'))),
    [string]$PreviousLab = $(Join-Path $env:USERPROFILE 'Documents\Flip-Lab\FLIX-MF03-CONTROLFLOWFIX-20261209202817')
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$expectedSparse = '54BA920AFAC58EA3BD36DE2445E151928B4232AE9603CB55FA02250FE17A63D9'
$authThumb = '16B8325FB634A9C5F497E7159531B8EED4CB3239'
$map = Join-Path $LabRoot 'evidence\version-map.jsonl'
if (Test-Path -LiteralPath $map) { Remove-Item -LiteralPath $map -Force }
foreach ($dir in @('evidence', 'output', 'packages', 'bundle-vm')) {
    New-Item -ItemType Directory -Path (Join-Path $LabRoot $dir) -Force | Out-Null
}
$sparseName = 'Flix.ShellModern.Candidate.06C_1.0.8.0_neutral_desktop5_sparse.msix'
$sparseSrc = Join-Path $PreviousLab "packages\$sparseName"
if (-not (Test-Path -LiteralPath $sparseSrc)) { throw "Sparse sorgente assente: $sparseSrc" }
$sparse = Join-Path $LabRoot "packages\$sparseName"
Copy-Item -LiteralPath $sparseSrc -Destination $sparse -Force
$sparseHash = (Get-FileHash -LiteralPath $sparse -Algorithm SHA256).Hash
if ($sparseHash -ne $expectedSparse) { throw "Hash sparse 1.0.8.0 non conforme: $sparseHash" }
$unsignedSrc = $sparseSrc -replace '\.msix$', '.unsigned.msix'
$unsigned = $sparse -replace '\.msix$', '.unsigned.msix'
if (Test-Path -LiteralPath $unsignedSrc) { Copy-Item -LiteralPath $unsignedSrc -Destination $unsigned -Force }
$sig = Get-AuthenticodeSignature -LiteralPath $sparse
$sigOk = ($sig.Status -eq 'Valid') -or ($sig.Status -eq 'UnknownError' -and $sig.SignerCertificate -and $sig.SignerCertificate.Thumbprint -eq $authThumb)
if (-not $sigOk) { throw "Firma sparse non accettabile: $($sig.Status)" }
if (-not $sig.SignerCertificate -or $sig.SignerCertificate.Thumbprint -ne $authThumb) { throw "Thumbprint non autorizzato" }
[pscustomobject]@{
    sparseSha256 = $sparseHash
    signatureStatus = [string]$sig.Status
    thumbprint = $sig.SignerCertificate.Thumbprint
    trustStoreModified = $false
    note = 'Catena LAB non alterata. Valid va verificato sulla VM.'
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $LabRoot 'evidence\sparse-signature-build-host.json') -Encoding UTF8

& (Join-Path $PSScriptRoot 'Package-ShipSelfContained.ps1') -LabRoot $LabRoot -EmbedPeMsixIdentity | Out-Null
& (Join-Path $PSScriptRoot 'Package-LabSelfContained.ps1') -LabRoot $LabRoot -EmbedPeMsixIdentity | Out-Null
$ship = Join-Path $LabRoot 'build-ship-installer'
$labPayload = Join-Path $LabRoot 'build-lab-installer'
& (Join-Path $PSScriptRoot 'Verify-ShipPayloadIntegrity.ps1') -PayloadRoot $ship -EvidencePath (Join-Path $LabRoot 'evidence\payload-integrity.json') | Out-Null
& (Join-Path $PSScriptRoot 'Verify-ShipPayloadIntegrity.ps1') -PayloadRoot $labPayload -EvidencePath (Join-Path $LabRoot 'evidence\payload-integrity-lab.json') | Out-Null

& (Join-Path $PSScriptRoot 'Test-FlixInstallerIssCanonical.ps1') -EvidenceDir (Join-Path $LabRoot 'evidence\iss-canonical') -LabBaselineVersion '1.0.29.0' -LabTargetVersion '1.0.30.0' -ShipVersion '1.0.29.0' | Out-Null
& (Join-Path $PSScriptRoot 'Test-FlixInstallerControlFlow.ps1') -EvidenceDir (Join-Path $LabRoot 'evidence\controlflow') | Out-Null
& (Join-Path $PSScriptRoot 'Test-FlixInstallerRollbackLocal.ps1') -FlixExe (Join-Path $labPayload 'Flix.exe') -EvidenceDir (Join-Path $LabRoot 'evidence\local-rollback') | Out-Null
[pscustomobject]@{
    shipIssSource = 'FLIX-Setup-LAB.iss'
    legacyIssInRepo = 'FLIX-Setup.iss'
    note = 'SHIP MF03 compila FLIX-Setup-LAB.iss via Invoke-FlixInnoStage; FLIX-Setup.iss legacy non transazionale.'
    labInclude = 'FlixInstallerUninstallKeyAssert.inc'
} | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $LabRoot 'evidence\ship-iss-source.json') -Encoding UTF8

function Test-BinaryContains([string]$Path, [string]$Needle) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    $pattern = [Text.Encoding]::Unicode.GetBytes($Needle)
    for ($i = 0; $i -le $bytes.Length - $pattern.Length; $i++) {
        $match = $true
        for ($j = 0; $j -lt $pattern.Length; $j++) {
            if ($bytes[$i + $j] -ne $pattern[$j]) { $match = $false; break }
        }
        if ($match) { return $true }
    }
    return $false
}
$shipDll = Join-Path $ship 'Flix.dll'
$labDll = Join-Path $labPayload 'Flix.dll'
$shipFault = Test-BinaryContains $shipDll 'FLIX_LAB_INJECT_FAULT'
$labFault = Test-BinaryContains $labDll 'FLIX_LAB_INJECT_FAULT'
if ($shipFault) { throw 'Flix.dll SHIP contiene FLIX_LAB_INJECT_FAULT.' }
if (-not $labFault) { throw 'Flix.dll LAB non contiene FLIX_LAB_INJECT_FAULT.' }

. (Join-Path $PSScriptRoot 'Get-InnoSetupCompiler.ps1')
$iscc = Get-InnoSetupCompiler
if (-not $iscc) { throw 'ISCC assente: impossibile produrre candidati installer.' }
$bundle = Join-Path $LabRoot 'bundle-vm'

function Get-RelativeFiles([string]$Root) {
    $list = New-Object System.Collections.Generic.List[string]
    foreach ($file in (Get-ChildItem -LiteralPath $Root -Recurse -File)) {
        $rel = $file.FullName.Substring($Root.Length).TrimStart('\') -replace '\\', '/'
        [void]$list.Add($rel)
    }
    return $list
}

function Write-DistributionManifest([string]$Path, [string[]]$Files) {
    $quoted = $Files | ForEach-Object { '"' + ($_ -replace '"', '') + '"' }
    $json = '{"Schema":"flix-installer-distribution/1","Files":[' + ($quoted -join ',') + ']}'
    [IO.File]::WriteAllText($Path, $json)
}

function Invoke-FlixInnoStage {
    param([string]$SetupVersion, [string]$PayloadRoot, [string]$OutputBaseName, [string]$Category)
    $staging = Join-Path $LabRoot "installer-staging-$SetupVersion-$Category"
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
    New-Item -ItemType Directory -Path (Join-Path $staging 'packages') -Force | Out-Null
    Copy-Item -LiteralPath $PayloadRoot -Destination (Join-Path $staging 'payload') -Recurse -Force
    Set-Content -LiteralPath (Join-Path $staging 'payload\flix-package-version.txt') -Value $SetupVersion -Encoding ASCII -NoNewline
    $scriptDest = Join-Path $staging 'payload\scripts'
    New-Item -ItemType Directory -Path $scriptDest -Force | Out-Null
    $register = if ($Category -eq 'SHIP') { 'Register-FlixSparsePackage.ps1' } else { 'Register-FlixSparsePackage.lab.ps1' }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $register) -Destination (Join-Path $scriptDest 'Register-FlixSparsePackage.ps1') -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Unregister-FlixSparsePackage.ps1') -Destination $scriptDest -Force
    Copy-Item -LiteralPath $sparse -Destination (Join-Path $staging 'packages') -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FLIX-Setup-LAB.iss'), (Join-Path $PSScriptRoot 'FlixInstallerUninstallKeyAssert.inc') -Destination $staging -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Open-FlixInstallerTransaction.ps1'), (Join-Path $PSScriptRoot 'Copy-FlixTxnHost.ps1') -Destination $staging -Force
    & (Join-Path $PSScriptRoot 'Prepare-InstallerBranding.ps1') -OutputDir (Join-Path $staging 'branding') | Out-Null
    $files = New-Object System.Collections.Generic.List[string]
    foreach ($rel in (Get-RelativeFiles (Join-Path $staging 'payload'))) { [void]$files.Add($rel) }
    [void]$files.Add('packages/' + $sparseName)
    foreach ($brand in (Get-ChildItem -LiteralPath (Join-Path $staging 'branding') -File)) {
        if ($brand.Name -eq 'flix-installer.ico' -or $brand.Name -like 'flix-wizard-*.bmp') {
            [void]$files.Add('branding/' + $brand.Name)
        }
    }
    $manifest = Join-Path $staging 'distribution-manifest.json'
    Write-DistributionManifest $manifest ($files.ToArray())
    $distSha = (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash
    Push-Location $staging
    try {
        & $iscc "/DMyAppVersion=$SetupVersion" "/DMySparsePackage=$sparseName" "/DMyOutputBaseFilename=$OutputBaseName" "/DMyDistributionSha=$distSha" "/O$LabRoot\output" "/F$OutputBaseName" 'FLIX-Setup-LAB.iss'
        if ($LASTEXITCODE -ne 0) { throw "ISCC $SetupVersion $Category rc=$LASTEXITCODE" }
    }
    finally { Pop-Location }
    $setupExe = Join-Path $LabRoot "output\$OutputBaseName.exe"
    $stagedPayload = Join-Path $staging 'payload'
    $regText = Get-Content -LiteralPath (Join-Path $scriptDest 'Register-FlixSparsePackage.ps1') -Raw
    [pscustomobject]@{
        setup = $SetupVersion
        category = $Category
        distributionSha256 = $distSha
        distributionFileCount = $files.Count
        payloadVersion = (Get-Content -LiteralPath (Join-Path $stagedPayload 'flix-package-version.txt') -Raw)
        registerHasSparseFault = $regText.Contains('FLIX_BLOCK_SPARSE_REGISTER')
        payloadFlixDllSha256 = (Get-FileHash -LiteralPath (Join-Path $PayloadRoot 'Flix.dll') -Algorithm SHA256).Hash
        versionFileSha256 = (Get-FileHash -LiteralPath (Join-Path $stagedPayload 'flix-package-version.txt') -Algorithm SHA256).Hash
        setupExeSha256 = (Get-FileHash -LiteralPath $setupExe -Algorithm SHA256).Hash
        uninstallRegistryKeyTemplate = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}_is1'
    } | ConvertTo-Json -Compress | Add-Content (Join-Path $LabRoot 'evidence\version-map.jsonl')
    return [pscustomobject]@{ setupExe = $setupExe; stagedPayload = $stagedPayload }
}

$shipStage = Invoke-FlixInnoStage -SetupVersion '1.0.29.0' -PayloadRoot $ship -OutputBaseName 'FLIX-Setup-1.0.29.0-x64' -Category 'SHIP'
$labBaselineStage = Invoke-FlixInnoStage -SetupVersion '1.0.29.0' -PayloadRoot $labPayload -OutputBaseName 'FLIX-Setup-LAB-1.0.29.0-x64' -Category 'LAB-FAULT'
$labTargetStage = Invoke-FlixInnoStage -SetupVersion '1.0.30.0' -PayloadRoot $labPayload -OutputBaseName 'FLIX-Setup-LAB-1.0.30.0-x64' -Category 'LAB-FAULT'

$probeStaging = Join-Path $LabRoot 'probe-staging'
if (Test-Path -LiteralPath $probeStaging) { Remove-Item -LiteralPath $probeStaging -Recurse -Force }
New-Item -ItemType Directory -Path $probeStaging -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FLIX-Setup-CanonicalProbe.iss'), (Join-Path $PSScriptRoot 'FlixInstallerUninstallKeyAssert.inc') -Destination $probeStaging -Force
Push-Location $probeStaging
try {
    & $iscc "/O$LabRoot\output" '/FFLIX-Setup-CanonicalProbe' 'FLIX-Setup-CanonicalProbe.iss'
    if ($LASTEXITCODE -ne 0) { throw "ISCC probe rc=$LASTEXITCODE" }
}
finally { Pop-Location }

$shipExe = Join-Path $ship 'Flix.exe'
$labExe = Join-Path $labPayload 'Flix.exe'
$shipProbe = Join-Path $LabRoot 'evidence\ship-cli-probe'
New-Item -ItemType Directory -Path $shipProbe -Force | Out-Null
$env:FLIX_TEST_EVIDENCE_ROOT = $shipProbe
$shipProc = Start-Process -FilePath $shipExe -ArgumentList @('--test-input', '--evidence', $shipProbe) -Wait -PassThru -WindowStyle Hidden
$shipCli = $shipProc.ExitCode
if ($shipCli -ne 2) { throw "SHIP ha accettato --test-input (exit $shipCli)." }
$labProbe = Join-Path $LabRoot 'evidence\lab-input-probe'
New-Item -ItemType Directory -Path $labProbe -Force | Out-Null
$env:FLIX_TEST_EVIDENCE_ROOT = $labProbe
$labProc = Start-Process -FilePath $labExe -ArgumentList @('--test-input', '--evidence', $labProbe) -Wait -PassThru -WindowStyle Hidden
if ($labProc.ExitCode -ne 0) { throw "InputTests LAB falliti (exit $($labProc.ExitCode))." }

function Export-PayloadInventory([string]$Root, [string]$OutFile) {
    $rows = Get-ChildItem -LiteralPath $Root -Recurse -File | ForEach-Object {
        [pscustomobject]@{
            relative = $_.FullName.Substring($Root.Length).TrimStart('\').Replace('\', '/')
            sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
            bytes = $_.Length
        }
    }
    $rows | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath $OutFile -Encoding UTF8
    return $rows
}

$shipInventory = Join-Path $bundle 'installer-payload-inventory-ship.json'
$labBaselineInventory = Join-Path $bundle 'installer-payload-inventory-lab.json'
$labTargetInventory = Join-Path $bundle 'installer-payload-inventory-lab-target.json'
Export-PayloadInventory $ship $shipInventory | Out-Null
$baselineRows = Export-PayloadInventory $labBaselineStage.stagedPayload $labBaselineInventory
$targetRows = Export-PayloadInventory $labTargetStage.stagedPayload $labTargetInventory
$baselineVersionHash = (Get-FileHash -LiteralPath (Join-Path $labBaselineStage.stagedPayload 'flix-package-version.txt') -Algorithm SHA256).Hash
$targetVersionHash = (Get-FileHash -LiteralPath (Join-Path $labTargetStage.stagedPayload 'flix-package-version.txt') -Algorithm SHA256).Hash
if ($baselineVersionHash -eq $targetVersionHash) { throw 'Inventari LAB: flix-package-version.txt non differisce fra baseline e target.' }
if ((Get-FileHash -LiteralPath $labBaselineInventory -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $labTargetInventory -Algorithm SHA256).Hash) {
    throw 'Inventari LAB baseline/target hanno lo stesso hash complessivo.'
}
[pscustomobject]@{
    baselineVersion = '1.0.29.0'
    targetVersion = '1.0.30.0'
    versionFileBaselineSha256 = $baselineVersionHash
    versionFileTargetSha256 = $targetVersionHash
    versionFileRelative = 'flix-package-version.txt'
    baselineInventory = $labBaselineInventory
    targetInventory = $labTargetInventory
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $bundle 'installer-payload-inventory-diff.json') -Encoding UTF8

$artifacts = @(
    (Join-Path $LabRoot 'output\FLIX-Setup-1.0.29.0-x64.exe'),
    (Join-Path $LabRoot 'output\FLIX-Setup-LAB-1.0.29.0-x64.exe'),
    (Join-Path $LabRoot 'output\FLIX-Setup-LAB-1.0.30.0-x64.exe'),
    (Join-Path $LabRoot 'output\FLIX-Setup-CanonicalProbe.exe'),
    $sparse
)
foreach ($artifact in $artifacts) {
    if (-not (Test-Path -LiteralPath $artifact)) { throw "Artefatto assente: $artifact" }
    Copy-Item -LiteralPath $artifact -Destination $bundle -Force
}
if (Test-Path -LiteralPath $unsigned) { Copy-Item -LiteralPath $unsigned -Destination $bundle -Force }
Copy-Item -LiteralPath (Join-Path $LabRoot 'evidence\iss-canonical\iss-canonical-evidence.json') -Destination (Join-Path $bundle 'iss-canonical-evidence.json') -Force
$preEvidence = Join-Path $LabRoot 'evidence\iss-canonical'
Get-ChildItem -LiteralPath $preEvidence -Filter '*.preprocessed.iss' | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $bundle -Force
}
if (-not (Get-ChildItem -LiteralPath $bundle -Filter '*.preprocessed.iss')) { throw 'Preprocessati obbligatori assenti nel bundle.' }

$manual = @'
# PROCEDURA COLLAUDO MANUALE VM — MF03 CONTROLFLOWFIX

## Pre-requisito (obbligatorio)
1. Eseguire **solo sulla VM** `FLIX-Setup-CanonicalProbe.exe` (silent `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART`).
2. Eseguire con log persistente: `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG="%TEMP%\flix-canonical-probe.log"` — nel log devono comparire `VerifyOk=True` e gli Actual*/Expected*.

## Scenario A — configure fault (LAB baseline)
1. Installare `FLIX-Setup-LAB-1.0.27.0-x64.exe` silent.
2. Exit code **41**; nessuna esecuzione sparse/commit dopo rollback configure verificato.
3. Nessuna chiave uninstall canonica residua se primo install.

## Scenario B — update + rollback registry DWORD
1. Baseline LAB 1.0.27.0 con `DisplayVersion`/`EstimatedSize` preesistenti.
2. Target 1.0.28.0, rollback: ripristino valori e tipi (REG_SZ + REG_DWORD).

## Scenario C — seal / sparse / commit fail-through
Verificare codici 44/42/43 e assenza fasi successive (log `installer-inno.log`).

## Scenario D / SHIP / FV-022
1. `FLIX-Setup-1.0.27.0-x64.exe` senza fault LAB.
2. Disinstallazione `/FLIXREMOVEUSERDATA=YES` — metadati estensione possono persistere (FV-022).

Sparse MSIX **1.0.8.0** invariato.
'@
Set-Content -LiteralPath (Join-Path $bundle 'PROCEDURA-COLLAUDO-MANUALE-VM.md') -Value $manual -Encoding UTF8
Set-Content -LiteralPath (Join-Path $bundle 'BASELINE-MF03.txt') -Value 'MF03 baseline transazionale v2 — TRANSACTIONGATEFIX 1.0.29.0' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $bundle 'authorized-vm-snapshot.txt') -Value 'LABFLIX-VM — esecuzione probe autorizzata prerequisito collaudo' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $bundle 'ROOT-CAUSE-INST03-TRANSACTIONGATE.md') -Value @'
# ROOT CAUSE INST-03 TRANSACTIONGATEFIX

1. **Probe** — report in `{tmp}` rimosso alla chiusura Inno; `MyAppId` probe non allineato al candidato; nessun exit fail-closed.
2. **Fail-closed schema 2** — validazione chiave uninstall e registro bypassabile con valori vuoti, stato incompleto o `--skip-registry` nei comandi txn produttivi.
3. **Snapshot registry** — tipi CLR/continue in PS e assenza verifica pre/post cancellazione in rollback C#.
4. **Sparse/disinstallazione** — esito `sparse-rollback` ignorato; sparse rimosso prima di `uninstall-prepare`; `WizardSilent` al posto di `UninstallSilent`.
5. **Evidenze build** — preprocessati opzionali (`SilentlyContinue`) e Observed* non sempre estratti da ISCC `/E`.
'@ -Encoding UTF8
Set-Content -LiteralPath (Join-Path $bundle 'RAPPORTO-MF03-TRANSACTIONGATEFIX.md') -Value (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RAPPORTO-MF03-TRANSACTIONGATEFIX-TEMPLATE.md') -Raw -ErrorAction SilentlyContinue) -Encoding UTF8
if (-not (Test-Path -LiteralPath (Join-Path $bundle 'RAPPORTO-MF03-TRANSACTIONGATEFIX.md'))) {
    Set-Content -LiteralPath (Join-Path $bundle 'RAPPORTO-MF03-TRANSACTIONGATEFIX.md') -Value 'Rapporto generato dallo script di build TRANSACTIONGATEFIX.' -Encoding UTF8
}
Copy-Item -LiteralPath (Join-Path $LabRoot 'evidence\ship-iss-source.json') -Destination $bundle -Force

& (Join-Path $PSScriptRoot 'Write-LabShipIsolationEvidence.ps1') -LabRoot $LabRoot -BundleDir $bundle | Out-Null
$isolation = Get-Content -LiteralPath (Join-Path $bundle 'lab-ship-payload-isolation.json') -Raw | ConvertFrom-Json
$isolation | Add-Member -NotePropertyName shipDllContainsConfigureFault -NotePropertyValue $shipFault -Force
$isolation | Add-Member -NotePropertyName labDllContainsConfigureFault -NotePropertyValue $labFault -Force
$isolation | Add-Member -NotePropertyName shipCliTestInputExit -NotePropertyValue $shipCli -Force
$isolation | Add-Member -NotePropertyName sparseVersion -NotePropertyValue '1.0.8.0' -Force
$isolation | Add-Member -NotePropertyName sparseSha256 -NotePropertyValue $sparseHash -Force
$isolation | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $bundle 'lab-ship-payload-isolation.json') -Encoding UTF8
Copy-Item -LiteralPath (Join-Path $bundle 'lab-ship-payload-isolation.json') -Destination (Join-Path $LabRoot 'evidence\lab-ship-payload-isolation.json') -Force

$candidates = @(
    @{ name = 'FLIX-Setup-1.0.29.0-x64.exe'; version = '1.0.29.0'; category = 'SHIP' },
    @{ name = 'FLIX-Setup-LAB-1.0.29.0-x64.exe'; version = '1.0.29.0'; category = 'LAB' },
    @{ name = 'FLIX-Setup-LAB-1.0.30.0-x64.exe'; version = '1.0.30.0'; category = 'LAB' }
) | ForEach-Object {
    $path = Join-Path $bundle $_.name
    [pscustomobject]@{ name = $_.name; version = $_.version; category = $_.category; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
}
$candidates | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $bundle 'installer-candidates.json') -Encoding UTF8
Copy-Item -LiteralPath (Join-Path $bundle 'installer-candidates.json') -Destination (Join-Path $LabRoot 'evidence\installer-candidates.json') -Force

$manifestPath = Join-Path $bundle 'SHA256SUMS.txt'
$lines = New-Object System.Collections.Generic.List[string]
foreach ($file in (Get-ChildItem -LiteralPath $bundle -Recurse -File)) {
    if ($file.Name -eq 'SHA256SUMS.txt') { continue }
    $rel = $file.FullName.Substring($bundle.Length).TrimStart('\').Replace('\', '/')
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    [void]$lines.Add("$hash  $rel")
}
$lines | Sort-Object | Set-Content -LiteralPath $manifestPath -Encoding ASCII

Write-Output "LAB=$LabRoot"
Write-Output "BUNDLE=$bundle"
Write-Output "SHIP_DLL=$((Get-FileHash -LiteralPath $shipDll -Algorithm SHA256).Hash)"
Write-Output "LAB_DLL=$((Get-FileHash -LiteralPath $labDll -Algorithm SHA256).Hash)"
Write-Output "VERSION_BASELINE=$baselineVersionHash"
Write-Output "VERSION_TARGET=$targetVersionHash"