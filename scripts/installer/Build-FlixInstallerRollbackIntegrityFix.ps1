#requires -Version 5.1
param(
    [string]$LabRoot = $(Join-Path (Join-Path $env:USERPROFILE 'Documents\Flip-Lab') ('FLIX-MF03-ROLLBACKINTEGRITYFIX-' + (Get-Date -Format 'yyyyMMddHHmmss'))),
    [string]$PreviousLab = $(Join-Path $env:USERPROFILE 'Documents\Flip-Lab\FLIX-MF03-TRANSACTIONGATEFIX-20261209220102'),
    [switch]$ResumeFromProbe
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$expectedHead = '6599ca5713199f06ac3b628d37d5af0b05e7e209'
$expectedSparse = '54BA920AFAC58EA3BD36DE2445E151928B4232AE9603CB55FA02250FE17A63D9'
$authThumb = '16B8325FB634A9C5F497E7159531B8EED4CB3239'
$shipVersion = '1.0.31.0'
$labBaselineVersion = '1.0.31.0'
$labTargetVersion = '1.0.32.0'
$runFull = -not $ResumeFromProbe
if ($runFull) {
    if (Test-Path -LiteralPath $LabRoot) { throw "Laboratorio già presente, non sovrascrivere: $LabRoot" }
    New-Item -ItemType Directory -Path $LabRoot -Force | Out-Null
}
elseif (-not (Test-Path -LiteralPath $LabRoot)) {
    throw "ResumeFromProbe richiede un laboratorio esistente: $LabRoot"
}
$map = Join-Path $LabRoot 'evidence\version-map.jsonl'
foreach ($dir in @('evidence', 'output', 'packages', 'bundle-vm')) {
    New-Item -ItemType Directory -Path (Join-Path $LabRoot $dir) -Force | Out-Null
}

if ($runFull) {
Push-Location $repo
try {
    $head = (git rev-parse HEAD).Trim()
    $status = git status --short
    $branch = (git rev-parse --abbrev-ref HEAD).Trim()
}
finally { Pop-Location }
[pscustomobject]@{
    expectedHead = $expectedHead
    actualHead = $head
    branch = $branch
    workingTree = @($status)
    headMatches = ($head -eq $expectedHead)
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $LabRoot 'evidence\working-tree.json') -Encoding UTF8
if ($head -ne $expectedHead) { throw "HEAD inatteso: $head (atteso $expectedHead)" }
if ($branch -ne 'sviluppo-personalizzato') { throw "Branch inatteso: $branch" }

$sparseName = 'Flix.ShellModern.Candidate.06C_1.0.8.0_neutral_desktop5_sparse.msix'
$sparseSrc = Join-Path $PreviousLab "packages\$sparseName"
if (-not (Test-Path -LiteralPath $sparseSrc)) {
    $sparseSrc = Join-Path $PreviousLab "bundle-vm\$sparseName"
}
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
    note = 'Sparse 1.0.8.0 invariato. Nessuna nuova firma. Catena LAB non alterata.'
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $LabRoot 'evidence\sparse-signature-build-host.json') -Encoding UTF8

& (Join-Path $PSScriptRoot 'Package-ShipSelfContained.ps1') -LabRoot $LabRoot -EmbedPeMsixIdentity | Out-Null
& (Join-Path $PSScriptRoot 'Package-LabSelfContained.ps1') -LabRoot $LabRoot -EmbedPeMsixIdentity | Out-Null
$ship = Join-Path $LabRoot 'build-ship-installer'
$labPayload = Join-Path $LabRoot 'build-lab-installer'
& (Join-Path $PSScriptRoot 'Verify-ShipPayloadIntegrity.ps1') -PayloadRoot $ship -EvidencePath (Join-Path $LabRoot 'evidence\payload-integrity.json') | Out-Null
& (Join-Path $PSScriptRoot 'Verify-ShipPayloadIntegrity.ps1') -PayloadRoot $labPayload -EvidencePath (Join-Path $LabRoot 'evidence\payload-integrity-lab.json') | Out-Null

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
$inputJson = Join-Path $labProbe 'logs\input-tests.json'
if (-not (Test-Path -LiteralPath $inputJson)) { throw 'input-tests.json assente.' }
$inputDoc = Get-Content -LiteralPath $inputJson -Raw | ConvertFrom-Json
$inputPassed = [int]$inputDoc.passed
$inputFailed = [int]$inputDoc.failed
if ($inputFailed -ne 0) { throw "InputTests LAB FAILED=$inputFailed" }

& (Join-Path $PSScriptRoot 'Test-FlixInstallerControlFlow.ps1') -EvidenceDir (Join-Path $LabRoot 'evidence\controlflow')
& (Join-Path $PSScriptRoot 'Test-FlixInstallerSparseSimulated.ps1') -EvidenceDir (Join-Path $LabRoot 'evidence\sparse-simulated')
& (Join-Path $PSScriptRoot 'Test-FlixInstallerRollbackLocal.ps1') -FlixExe $labExe -EvidenceDir (Join-Path $LabRoot 'evidence\local-rollback')
}

. (Join-Path $PSScriptRoot 'Get-InnoSetupCompiler.ps1')
$iscc = Get-InnoSetupCompiler
if (-not $iscc) { throw 'ISCC assente: impossibile produrre candidati installer.' }
$isccHash = (Get-FileHash -LiteralPath $iscc -Algorithm SHA256).Hash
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

function Prepare-FlixInnoStage {
    param([string]$SetupVersion, [string]$PayloadRoot, [string]$OutputBaseName, [string]$Category)
    $staging = Join-Path $LabRoot "installer-staging-$SetupVersion-$Category"
    if (Test-Path -LiteralPath $staging) { throw "Staging già presente: $staging" }
    New-Item -ItemType Directory -Path (Join-Path $staging 'packages') -Force | Out-Null
    Copy-Item -LiteralPath $PayloadRoot -Destination (Join-Path $staging 'payload') -Recurse -Force
    Set-Content -LiteralPath (Join-Path $staging 'payload\flix-package-version.txt') -Value $SetupVersion -Encoding ASCII -NoNewline
    $scriptDest = Join-Path $staging 'payload\scripts'
    New-Item -ItemType Directory -Path $scriptDest -Force | Out-Null
    $register = if ($Category -eq 'SHIP') { 'Register-FlixSparsePackage.ps1' } else { 'Register-FlixSparsePackage.lab.ps1' }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $register) -Destination (Join-Path $scriptDest 'Register-FlixSparsePackage.ps1') -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Unregister-FlixSparsePackage.ps1') -Destination $scriptDest -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FlixSparsePackageState.ps1') -Destination $scriptDest -Force
    Copy-Item -LiteralPath $sparse -Destination (Join-Path $staging 'packages') -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FLIX-Setup-LAB.iss'), (Join-Path $PSScriptRoot 'FlixInstallerUninstallKeyAssert.inc') -Destination $staging -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Open-FlixInstallerTransaction.ps1'), (Join-Path $PSScriptRoot 'Copy-FlixTxnHost.ps1'), (Join-Path $PSScriptRoot 'FlixSparsePackageState.ps1') -Destination $staging -Force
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
    if (-not (Test-Path -LiteralPath (Join-Path $scriptDest 'FlixSparsePackageState.ps1'))) {
        throw "FlixSparsePackageState.ps1 assente nello staging $Category"
    }
    return [pscustomobject]@{
        staging = $staging
        setupVersion = $SetupVersion
        outputBaseName = $OutputBaseName
        category = $Category
        distributionSha = $distSha
        stagedPayload = Join-Path $staging 'payload'
        filesCount = $files.Count
        isccDefines = @(
            "/DMyAppVersion=$SetupVersion",
            "/DMySparsePackage=$sparseName",
            "/DMyOutputBaseFilename=$OutputBaseName",
            "/DMyDistributionSha=$distSha"
        )
    }
}

function Compile-FlixInnoStage {
    param($Stage)
    $logPath = Join-Path $LabRoot ("evidence\iscc-" + $Stage.category + "-" + $Stage.setupVersion + ".log")
    $cmdPath = Join-Path $LabRoot ("evidence\iscc-" + $Stage.category + "-" + $Stage.setupVersion + ".cmd.txt")
    $outDir = Join-Path $LabRoot 'output'
    $allArgs = $Stage.isccDefines + @("/O$outDir", "/F$($Stage.outputBaseName)", 'FLIX-Setup-LAB.iss')
    ($iscc + ' ' + ($allArgs -join ' ')) | Set-Content -LiteralPath $cmdPath -Encoding UTF8
    Push-Location $Stage.staging
    try {
        $preOut = & $iscc @allArgs 2>&1
        $rc = $LASTEXITCODE
    }
    finally { Pop-Location }
    $joined = ($preOut | ForEach-Object { [string]$_ }) -join "`n"
    $joined | Set-Content -LiteralPath $logPath -Encoding UTF8
    if ($rc -ne 0) { throw "ISCC $($Stage.setupVersion) $($Stage.category) rc=$rc" }
    $setupExe = Join-Path $outDir ($Stage.outputBaseName + '.exe')
    if (-not (Test-Path -LiteralPath $setupExe)) { throw "Setup assente: $setupExe" }
    $stagedPayload = $Stage.stagedPayload
    $regText = Get-Content -LiteralPath (Join-Path $stagedPayload 'scripts\Register-FlixSparsePackage.ps1') -Raw
    [pscustomobject]@{
        setup = $Stage.setupVersion
        category = $Stage.category
        distributionSha256 = $Stage.distributionSha
        distributionFileCount = $Stage.filesCount
        payloadVersion = (Get-Content -LiteralPath (Join-Path $stagedPayload 'flix-package-version.txt') -Raw)
        registerHasSparseFault = $regText.Contains('FLIX_BLOCK_SPARSE_REGISTER')
        payloadFlixDllSha256 = (Get-FileHash -LiteralPath (Join-Path $stagedPayload 'Flix.dll') -Algorithm SHA256).Hash
        versionFileSha256 = (Get-FileHash -LiteralPath (Join-Path $stagedPayload 'flix-package-version.txt') -Algorithm SHA256).Hash
        setupExeSha256 = (Get-FileHash -LiteralPath $setupExe -Algorithm SHA256).Hash
        iscc = $iscc
        isccSha256 = $isccHash
        isccLogSha256 = (Get-FileHash -LiteralPath $logPath -Algorithm SHA256).Hash
        isccCmd = ($allArgs -join ' ')
        uninstallRegistryKeyTemplate = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}_is1'
    } | ConvertTo-Json -Compress | Add-Content (Join-Path $LabRoot 'evidence\version-map.jsonl')
    return [pscustomobject]@{ setupExe = $setupExe; stagedPayload = $stagedPayload; logPath = $logPath }
}

if ($runFull) {
$shipStage = Prepare-FlixInnoStage -SetupVersion $shipVersion -PayloadRoot $ship -OutputBaseName "FLIX-Setup-$shipVersion-x64" -Category 'SHIP'
$labBaselineStage = Prepare-FlixInnoStage -SetupVersion $labBaselineVersion -PayloadRoot $labPayload -OutputBaseName "FLIX-Setup-LAB-$labBaselineVersion-x64" -Category 'LAB-FAULT'
$labTargetStage = Prepare-FlixInnoStage -SetupVersion $labTargetVersion -PayloadRoot $labPayload -OutputBaseName "FLIX-Setup-LAB-$labTargetVersion-x64" -Category 'LAB-FAULT'
} else {
$wt = Get-Content -LiteralPath (Join-Path $LabRoot 'evidence\working-tree.json') -Raw | ConvertFrom-Json
$head = [string]$wt.actualHead
$branch = [string]$wt.branch
$ship = Join-Path $LabRoot 'build-ship-installer'
$labPayload = Join-Path $LabRoot 'build-lab-installer'
$shipDll = Join-Path $ship 'Flix.dll'
$labDll = Join-Path $labPayload 'Flix.dll'
$shipFault = $false
$labFault = $true
$inputDoc = Get-Content -LiteralPath (Join-Path $LabRoot 'evidence\lab-input-probe\logs\input-tests.json') -Raw | ConvertFrom-Json
$inputPassed = [int]$inputDoc.passed
$inputFailed = [int]$inputDoc.failed
$shipCli = 2
$sparseName = 'Flix.ShellModern.Candidate.06C_1.0.8.0_neutral_desktop5_sparse.msix'
$sparse = Join-Path $LabRoot "packages\$sparseName"
$unsigned = $sparse -replace '\.msix$', '.unsigned.msix'
$sparseHash = (Get-FileHash -LiteralPath $sparse -Algorithm SHA256).Hash
function Read-Stage([string]$SetupVersion, [string]$Category, [string]$OutputBaseName) {
    $staging = Join-Path $LabRoot "installer-staging-$SetupVersion-$Category"
    $manifest = Join-Path $staging 'distribution-manifest.json'
    return [pscustomobject]@{
        staging = $staging
        setupVersion = $SetupVersion
        outputBaseName = $OutputBaseName
        category = $Category
        distributionSha = (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash
        stagedPayload = Join-Path $staging 'payload'
    }
}
$shipStage = Read-Stage $shipVersion 'SHIP' "FLIX-Setup-$shipVersion-x64"
$labBaselineStage = Read-Stage $labBaselineVersion 'LAB-FAULT' "FLIX-Setup-LAB-$labBaselineVersion-x64"
$labTargetStage = Read-Stage $labTargetVersion 'LAB-FAULT' "FLIX-Setup-LAB-$labTargetVersion-x64"
}

$probeStaging = Join-Path $LabRoot 'probe-staging'
New-Item -ItemType Directory -Path $probeStaging -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FLIX-Setup-CanonicalProbe.iss'), (Join-Path $PSScriptRoot 'FlixInstallerUninstallKeyAssert.inc') -Destination $probeStaging -Force

& (Join-Path $PSScriptRoot 'Test-FlixInstallerIssCanonical.ps1') `
    -EvidenceDir (Join-Path $LabRoot 'evidence\iss-canonical') `
    -LabBaselineVersion $labBaselineVersion `
    -LabTargetVersion $labTargetVersion `
    -ShipVersion $shipVersion `
    -LabBaselineStaging $labBaselineStage.staging `
    -LabTargetStaging $labTargetStage.staging `
    -ShipStaging $shipStage.staging `
    -ProbeStaging $probeStaging

if ($runFull) {
$shipCompiled = Compile-FlixInnoStage -Stage $shipStage
$labBaselineCompiled = Compile-FlixInnoStage -Stage $labBaselineStage
$labTargetCompiled = Compile-FlixInnoStage -Stage $labTargetStage
} else {
$shipCompiled = [pscustomobject]@{ setupExe = Join-Path $LabRoot "output\$($shipStage.outputBaseName).exe"; stagedPayload = $shipStage.stagedPayload }
$labBaselineCompiled = [pscustomobject]@{ setupExe = Join-Path $LabRoot "output\$($labBaselineStage.outputBaseName).exe"; stagedPayload = $labBaselineStage.stagedPayload }
$labTargetCompiled = [pscustomobject]@{ setupExe = Join-Path $LabRoot "output\$($labTargetStage.outputBaseName).exe"; stagedPayload = $labTargetStage.stagedPayload }
}

$probeLog = Join-Path $LabRoot 'evidence\iscc-PROBE.log'
$probeCmd = Join-Path $LabRoot 'evidence\iscc-PROBE.cmd.txt'
$probeArgs = @("/O$LabRoot\output", '/FFLIX-Setup-CanonicalProbe', 'FLIX-Setup-CanonicalProbe.iss')
($iscc + ' ' + ($probeArgs -join ' ')) | Set-Content -LiteralPath $probeCmd -Encoding UTF8
Push-Location $probeStaging
try {
    $eap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $probeOut = & $iscc @probeArgs 2>&1
    $probeRc = $LASTEXITCODE
    $ErrorActionPreference = $eap
}
finally { Pop-Location }
($probeOut | ForEach-Object { [string]$_ }) -join "`n" | Set-Content -LiteralPath $probeLog -Encoding UTF8
if ($probeRc -ne 0) { throw "ISCC probe rc=$probeRc" }

[pscustomobject]@{
    shipIssSource = 'FLIX-Setup-LAB.iss'
    legacyIssInRepo = 'FLIX-Setup.iss'
    note = 'SHIP MF03 compila FLIX-Setup-LAB.iss via Compile-FlixInnoStage; FLIX-Setup.iss legacy non transazionale. Preprocessati generati dagli staging effettivi dopo preparazione input.'
    labInclude = 'FlixInstallerUninstallKeyAssert.inc'
    iscc = $iscc
    isccSha256 = $isccHash
} | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $LabRoot 'evidence\ship-iss-source.json') -Encoding UTF8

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
Export-PayloadInventory $shipCompiled.stagedPayload $shipInventory | Out-Null
$baselineRows = Export-PayloadInventory $labBaselineCompiled.stagedPayload $labBaselineInventory
$targetRows = Export-PayloadInventory $labTargetCompiled.stagedPayload $labTargetInventory
$baselineVersionHash = (Get-FileHash -LiteralPath (Join-Path $labBaselineCompiled.stagedPayload 'flix-package-version.txt') -Algorithm SHA256).Hash
$targetVersionHash = (Get-FileHash -LiteralPath (Join-Path $labTargetCompiled.stagedPayload 'flix-package-version.txt') -Algorithm SHA256).Hash
if ($baselineVersionHash -eq $targetVersionHash) { throw 'Inventari LAB: flix-package-version.txt non differisce fra baseline e target.' }
if ((Get-FileHash -LiteralPath $labBaselineInventory -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $labTargetInventory -Algorithm SHA256).Hash) {
    throw 'Inventari LAB baseline/target hanno lo stesso hash complessivo.'
}
[pscustomobject]@{
    baselineVersion = $labBaselineVersion
    targetVersion = $labTargetVersion
    shipVersion = $shipVersion
    versionFileBaselineSha256 = $baselineVersionHash
    versionFileTargetSha256 = $targetVersionHash
    versionFileRelative = 'flix-package-version.txt'
    shipInventoryFrom = $shipCompiled.stagedPayload
    baselineInventory = $labBaselineInventory
    targetInventory = $labTargetInventory
    note = 'Inventario SHIP generato dallo staging finale, non dal payload pre-staging.'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $bundle 'installer-payload-inventory-diff.json') -Encoding UTF8

$artifacts = @(
    (Join-Path $LabRoot "output\FLIX-Setup-$shipVersion-x64.exe"),
    (Join-Path $LabRoot "output\FLIX-Setup-LAB-$labBaselineVersion-x64.exe"),
    (Join-Path $LabRoot "output\FLIX-Setup-LAB-$labTargetVersion-x64.exe"),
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
Copy-Item -LiteralPath (Join-Path $LabRoot 'evidence\ship-iss-source.json') -Destination $bundle -Force
Copy-Item -LiteralPath (Join-Path $LabRoot 'evidence\working-tree.json') -Destination $bundle -Force

$issEvidence = Get-Content -LiteralPath (Join-Path $LabRoot 'evidence\iss-canonical\iss-canonical-evidence.json') -Raw | ConvertFrom-Json
$cfChecks = Get-Content -LiteralPath (Join-Path $LabRoot 'evidence\controlflow\controlflow-checks.json') -Raw | ConvertFrom-Json
$sparseChecks = Get-Content -LiteralPath (Join-Path $LabRoot 'evidence\sparse-simulated\sparse-simulated-checks.json') -Raw | ConvertFrom-Json
$localChecks = Get-Content -LiteralPath (Join-Path $LabRoot 'evidence\local-rollback\local-rollback-checks.json') -Raw | ConvertFrom-Json
$cfPass = @($cfChecks | Where-Object { $_.pass }).Count
$sparsePass = @($sparseChecks | Where-Object { $_.pass }).Count
$localPass = @($localChecks | Where-Object { $_.pass }).Count

$manual = @"
# PROCEDURA COLLAUDO MANUALE VM — MF03 ROLLBACKINTEGRITYFIX

Snapshot autorizzato: **MF03-INST-03-Clean**.

Non sostituisce gli scenari originari INST-03. Versioni effettive di questo laboratorio:

- Probe: ``FLIX-Setup-CanonicalProbe.exe``
- SHIP: ``FLIX-Setup-$shipVersion-x64.exe``
- LAB baseline: ``FLIX-Setup-LAB-$labBaselineVersion-x64.exe``
- LAB target: ``FLIX-Setup-LAB-$labTargetVersion-x64.exe``
- Sparse invariato: ``$sparseName`` (1.0.8.0)

## Pre-requisito (obbligatorio)
1. Ripristinare lo snapshot **MF03-INST-03-Clean**.
2. Eseguire **solo sulla VM** il probe preventivo ``FLIX-Setup-CanonicalProbe.exe`` silent:
   ``/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG="%TEMP%\flix-canonical-probe.log"``
3. Nel log persistente devono comparire ``VerifyOk=True`` e gli Actual*/Expected*. Exit code non zero se la verifica fallisce.
4. Il probe **non** installa payload e **non** registra uninstall. ``InnoCompiledAppIdValue`` è una ricostruzione Pascal, non l'identità uninstall dell'installer.

## Scenario A — prima installazione con fault configure
1. Installare ``FLIX-Setup-LAB-$labBaselineVersion-x64.exe`` silent con ``FLIX_LAB_INJECT_FAULT=configure``.
2. Exit atteso **41**; nessuna esecuzione sparse/commit dopo rollback configure verificato.
3. Nessuna chiave uninstall canonica residua. Nessuno sparse introdotto. File estranei conservati.

## Scenario B — aggiornamento con fault sparse
1. Installare baseline LAB $labBaselineVersion **senza** fault sparse, fino a sparse 1.0.8.0 registrato (``Flix.ShellModern.Candidate.06C`` / PFN ``Flix.ShellModern.Candidate.06C_vfzsx7f9pq3aw``).
2. Installare target ``FLIX-Setup-LAB-$labTargetVersion-x64.exe`` con ``FLIX_BLOCK_SPARSE_REGISTER=1`` (fault **prima** di Add-AppxPackage).
3. Lo sparse preesistente deve restare invariato (stessa identità, versione, utente, radice esterna).
4. Non dichiarare rollback complessivo riuscito se lo stato sparse non è verificato.
5. Exit atteso **42** solo se sparse pre-transazione è verificato **e** i file sono ripristinati.

## Scenario C — disinstallazione con fault uninstall-prepare
1. Partire da un'installazione LAB riuscita.
2. Disinstallare con ``FLIX_LAB_INJECT_FAULT=uninstall-prepare``.
3. La preparazione deve fallire **senza** alterare l'installazione precedente (payload, sparse, menu, ownership).
4. Abort nativo. Non invertire prepare e sparse-unregister.

## Scenario D — disinstallazione completa FV-022
1. Disinstallazione completa con ``/FLIXREMOVEUSERDATA=YES``.
2. Metadati estensione possono persistere (FV-022). Dati estranei conservati.

## Regressione SHIP separata
1. ``FLIX-Setup-$shipVersion-x64.exe`` senza fault LAB.
2. Nessun ``FLIX_LAB_INJECT_FAULT`` / ``FLIX_BLOCK_SPARSE_REGISTER`` nel binario SHIP.
3. Non usare ``Test-FlixInstallerRollbackVm.ps1`` su questo host.

Criterio di successo: **ripristino verificato dello stato precedente**, non il solo exit 0 delle singole operazioni.
"@
Set-Content -LiteralPath (Join-Path $bundle 'PROCEDURA-COLLAUDO-MANUALE-VM.md') -Value $manual -Encoding UTF8
Set-Content -LiteralPath (Join-Path $bundle 'BASELINE-MF03.txt') -Value "MF03 baseline transazionale v2 — ROLLBACKINTEGRITYFIX $shipVersion" -Encoding ASCII
Set-Content -LiteralPath (Join-Path $bundle 'authorized-vm-snapshot.txt') -Value 'MF03-INST-03-Clean — probe VM autorizzato solo dopo audit preventivo' -Encoding ASCII

$rootCause = @"
# ROOT CAUSE INST-03 ROLLBACKINTEGRITYFIX

Audit indipendente STEP 208.2 sul laboratorio TRANSACTIONGATEFIX. Non si corregge retroattivamente quel laboratorio (difformità unica: RAPPORTO-MF03-TRANSACTIONGATEFIX.md modificato 38 s dopo SHA256SUMS).

1. **Rollback sparse scenario B** — Unregister usava wildcard su Candidate.06C e veniva invocato incondizionatamente al fault ``FLIX_BLOCK_SPARSE_REGISTER`` (prima di Add-AppxPackage). Lo sparse baseline 1.0.8.0 poteva essere rimosso pur con rollback file exit 42.
2. **Finalizzazione anticipata** — ``VerifyAndFinish`` scriveva ``rolled-back`` ed eliminava il backup prima delle ultime operazioni Registry/menu. Un errore successivo lasciava stato terminale senza recupero.
3. **Commit schema 2** — assenza di stato o fase sconosciuta non devono valere come successo produttivo. Backup ed evidenze restano se il commit fallisce.
4. **Registry** — ``VerifyRestoredKey`` deve confrontare l'insieme completo nome/tipo/valore; snapshot incompleti/duplicati rifiutati; nessun downgrade implicito a schema 1.
5. **AppId** — nesting ISPP ambiguo; direttiva letterale ``AppId={{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}``. Il probe ricostruisce Pascal, non legge l'identità uninstall.
6. **Evidenze ISS** — preprocessati con hash placeholder EVIDENCE-*; Observed deve derivare da ISCC /E sugli staging effettivi.
7. **Scenario C** — prepare-fault non deve mutare l'installazione; sparse-unregister fallito ripristina prepare; prune non è falso successo. La catena uninstall resta sequenziale, non una transazione inversa completa.
"@
Set-Content -LiteralPath (Join-Path $bundle 'ROOT-CAUSE-INST03-ROLLBACKINTEGRITY.md') -Value $rootCause -Encoding UTF8

$shipSetupHash = (Get-FileHash -LiteralPath (Join-Path $bundle "FLIX-Setup-$shipVersion-x64.exe") -Algorithm SHA256).Hash
$labBaseSetupHash = (Get-FileHash -LiteralPath (Join-Path $bundle "FLIX-Setup-LAB-$labBaselineVersion-x64.exe") -Algorithm SHA256).Hash
$labTgtSetupHash = (Get-FileHash -LiteralPath (Join-Path $bundle "FLIX-Setup-LAB-$labTargetVersion-x64.exe") -Algorithm SHA256).Hash
$probeHash = (Get-FileHash -LiteralPath (Join-Path $bundle 'FLIX-Setup-CanonicalProbe.exe') -Algorithm SHA256).Hash
$bundleSparseHash = (Get-FileHash -LiteralPath (Join-Path $bundle $sparseName) -Algorithm SHA256).Hash

$rapporto = @"
# RAPPORTO MF03 ROLLBACKINTEGRITYFIX — STEP 209

Laboratorio: ``$LabRoot``
Branch: ``$branch``
HEAD: ``$head``
Data UTC: $((Get-Date).ToUniversalTime().ToString('o'))

## 1. Cause radice e correzioni

Vedere ``ROOT-CAUSE-INST03-ROLLBACKINTEGRITY.md``. Correzioni applicate nel working tree (nessun commit):

- Snapshot sparse pre-transazione in ``Open-FlixInstallerTransaction.ps1`` / ``InstallerTransaction.BeginWithDistribution``.
- ``Unregister-FlixSparsePackage.ps1 -RestoreFromTransaction``: identità esatta Name+PFN, nessun wildcard, preserve se invariato, restore verificato altrimenti.
- Fault LAB ``FLIX_BLOCK_SPARSE_REGISTER`` **prima** di ``Add-AppxPackage``.
- ISS: restore sparse da snapshot su fallimento sparse-register e txn-commit; rollback complessivo incompleto se sparse non verificato.
- ``VerifyAndFinish``: verifica payload, uninstall, menu preesistenti, sparse; **poi** stato ``rolled-back``; **poi** rimozione backup. Backup conservato se resta un errore.
- ``Commit`` schema 2: rifiuto se stato assente, fase non ``sealed``, postcondizioni fallite; percorso legacy separato.
- Registry: insieme completo in ``VerifyRestoredKey``; tipi Sz/DWord/ExpandSz; rifiuto tipi non supportati.
- AppId letterale escapato; probe documenta il limite Pascal.
- Preprocessati ISS dagli staging effettivi con ``MyDistributionSha`` reale.
- Uninstall: prepare prima di sparse-unregister; restore prepare se unregister fallisce; prune fail-closed. Marker/manifest non cancellati in prepare.

## 2. Stato pre/post regressioni comportamentali

| Caso | Prima (208.2) | Dopo |
| --- | --- | --- |
| First-install senza sparse | rollback poteva toccare sparse via wildcard | nessun pacchetto; PASS simulato + C# |
| Update, fault prima di Add-AppxPackage | sparse baseline rimosso | preservato; ``SPARSE_PRESERVED`` |
| Sparse modificato | restore cieco/wildcard | restore verificato allo snapshot |
| Sparse non verificabile | possibile rolled-back | begin/rollback incompleto, backup conservato |
| Errore dopo payload | stato terminale anticipato | fase non rolled-back, backup presente |
| Commit fallito | rischio cancellazione evidenze | backup e stato sealed conservati |
| Stato assente / fase invalida | commit success implicito | rifiuto produttivo |
| Registry insieme/tipi | verifica parziale | uguaglianza nome/tipo/dato + extra |
| Rollback idempotente alterato | possibile success | FAIL, fase rolled-back |
| Menu preesistenti in update | deactivate indiscriminato | ``MenusEnabledBefore`` li preserva |
| Uninstall prepare-fault | rischio mutazione | fault prima delle modifiche |
| Prune errore | rischio falso successo | FAIL PartialUninstall |
| AppId direttiva | macro non espansa / nesting | ``AppId={{B8E5D0D2-...}`` da ISCC /E |
| Preprocessati | placeholder EVIDENCE-* | SHA staging effettivi |

Suite: InputTests LAB **PASSED=$inputPassed FAILED=$inputFailed**. Control-flow **$cfPass** PASS. Sparse simulato **$sparsePass** PASS. Rollback locale PS→C# **$localPass** PASS. SHIP ``--test-input`` exit **$shipCli** (atteso 2).

## 3. Lifecycle transazionale e backup

Fasi schema 2: ``open`` → ``sealed`` / ``seal-partial`` → ``rolled-back`` (solo dopo postcondizioni) oppure commit che elimina stato.

Commit produttivo solo da ``sealed`` con backup presente, payload appartenente, postcondizioni OK. Cleanup commit: backup, prune ephemeral, stato, copia manifesto; ogni fallimento conserva ciò che resta e non è successo.

Rollback: payload → registry uninstall → menu solo se **non** preesistenti e percorso stabile/laboratorio → sparse (adapter C# o PS) → verifica → ``rolled-back`` → delete backup. Idempotente: rivalida postcondizioni; se alterate FAIL; ritenta delete backup residuo.

## 4. Recupero sparse e menu

Identità: ``Flix.ShellModern.Candidate.06C`` / PFN ``Flix.ShellModern.Candidate.06C_vfzsx7f9pq3aw`` / 1.0.8.0. Thumbprint certificato **non** è PublisherId.

Produzione sparse: script PS (C# non chiama Appx sull'host). Menu update: ``MenusEnabledBefore`` salta deactivate. First-install: deactivate solo su percorso stabile o laboratorio.

## 5. Limiti del probe

``InnoCompiledAppIdValue`` ricostruisce ``{GUID}`` in Pascal. Non è la direttiva AppId compilata né l'identità uninstall. Observed della direttiva proviene da ISCC ``/E``: ``$($issEvidence.ObservedAppIdDirective)``. L'identità uninstall reale si verifica nello scenario A in VM.

Probe: nessun payload, nessuna registrazione uninstall, log persistente, ExitCode ≠ 0 se verifica fallita, finalizzazione nativa.

## 6. Provenienza preprocessati

ISCC: ``$iscc`` SHA256 ``$isccHash``.

Staging e SHA manifesto:

- LAB baseline ${labBaselineVersion}: ``$($labBaselineStage.distributionSha)``
- LAB target ${labTargetVersion}: ``$($labTargetStage.distributionSha)``
- SHIP ${shipVersion}: ``$($shipStage.distributionSha)``

Observed embedded (da preprocessore, non costanti):

- baseline ``$($issEvidence.ObservedLabBaselineEmbeddedSha)``
- target ``$($issEvidence.ObservedLabTargetEmbeddedSha)``
- SHIP ``$($issEvidence.ObservedShipEmbeddedSha)``

## 7. Risultati PASS/FAIL/SKIP

- InputTests LAB: PASS $inputPassed / FAIL $inputFailed
- Control-flow: PASS $cfPass
- Sparse simulato: PASS $sparsePass
- Rollback locale: PASS $localPass
- ISS canonical preprocess: PASS (staging obbligatori)
- SHIP --test-input: PASS exit $shipCli
- Isolamento LAB/SHIP: PASS (fault marker solo LAB)
- Runtime VM scenari A–D: **SKIP** (nessun probe host; nessuna esecuzione installer sull'host)
- Test-FlixInstallerRollbackVm.ps1: **SKIP** (vietato)

## 8. File modificati (working tree)

Vedere ``working-tree.json``. Principali: ``InstallerTransaction.cs``, ``UninstallRegistrySnapshotIo.cs``, ``SparsePackageState.cs``, ``SetupManagerCore.cs``, ``SetupCommandLine.cs``, ``SetupTests.cs``, ``FLIX-Setup-LAB.iss``, ``FLIX-Setup.iss``, ``FLIX-Setup-CanonicalProbe.iss``, ``Open-FlixInstallerTransaction.ps1``, ``Unregister-FlixSparsePackage.ps1``, ``Register-FlixSparsePackage*.ps1``, ``FlixSparsePackageState.ps1``, test ISS/control-flow/local/sparse, questo script di build.

## 9. Hash candidati

- SHIP ``FLIX-Setup-$shipVersion-x64.exe``: ``$shipSetupHash``
- LAB baseline ``FLIX-Setup-LAB-$labBaselineVersion-x64.exe``: ``$labBaseSetupHash``
- LAB target ``FLIX-Setup-LAB-$labTargetVersion-x64.exe``: ``$labTgtSetupHash``
- Probe ``FLIX-Setup-CanonicalProbe.exe``: ``$probeHash``
- Sparse 1.0.8.0: ``$bundleSparseHash``

Manifest bundle: ``SHA256SUMS.txt`` generato per ultimo. Rilettura integrale dopo generazione.

## 10. Blocker residui

1. La disinstallazione resta **sequenziale** (prepare → sparse-unregister → prune), non una transazione inversa unica. Se unregister riesce e prune fallisce, lo sparse è già assente. Non è un falso successo (prune FAIL + Abort), ma il recupero sparse non è garantito da questa architettura. Blocker di completezza INST-03, non silenziato.
2. C# non verifica Appx reale: la qualifica sparse in VM dipende dagli script PS e dallo scenario B.
3. Probe non qualifica l'identità uninstall dell'installer.
4. Laboratorio storico TRANSACTIONGATEFIX: unica difformità SHA256SUMS su ``RAPPORTO-MF03-TRANSACTIONGATEFIX.md`` **preservata**.

UX-01, UX-12, UX-13, UX-11 REV.2 **non** implementati.

## 11. Stato working tree

HEAD ``$head`` su ``$branch``. Modifiche locali non committate (nessun commit/push/reset/stash eseguito da questo step). Dettaglio in ``working-tree.json``.

## Verdetto

**NON SUPERATO INST-03.**

**GO** esclusivamente per **audit preventivo** e successiva autorizzazione probe VM.

**NO-GO** per chiusura MF03 e pubblicazione.
"@
Set-Content -LiteralPath (Join-Path $bundle 'RAPPORTO-MF03-ROLLBACKINTEGRITYFIX.md') -Value $rapporto -Encoding UTF8

& (Join-Path $PSScriptRoot 'Write-LabShipIsolationEvidence.ps1') -LabRoot $LabRoot -BundleDir $bundle | Out-Null
$isolationPath = Join-Path $bundle 'lab-ship-payload-isolation.json'
$isolation = Get-Content -LiteralPath $isolationPath -Raw | ConvertFrom-Json
$isolation | Add-Member -NotePropertyName shipDllContainsConfigureFault -NotePropertyValue $shipFault -Force
$isolation | Add-Member -NotePropertyName labDllContainsConfigureFault -NotePropertyValue $labFault -Force
$isolation | Add-Member -NotePropertyName shipCliTestInputExit -NotePropertyValue $shipCli -Force
$isolation | Add-Member -NotePropertyName labInputTestsPassed -NotePropertyValue $inputPassed -Force
$isolation | Add-Member -NotePropertyName labInputTestsFailed -NotePropertyValue $inputFailed -Force
$isolation | Add-Member -NotePropertyName sparseVersion -NotePropertyValue '1.0.8.0' -Force
$isolation | Add-Member -NotePropertyName sparseSha256 -NotePropertyValue $sparseHash -Force
$isolation | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $isolationPath -Encoding UTF8
Copy-Item -LiteralPath $isolationPath -Destination (Join-Path $LabRoot 'evidence\lab-ship-payload-isolation.json') -Force

$candidates = @(
    @{ name = "FLIX-Setup-$shipVersion-x64.exe"; version = $shipVersion; category = 'SHIP' },
    @{ name = "FLIX-Setup-LAB-$labBaselineVersion-x64.exe"; version = $labBaselineVersion; category = 'LAB' },
    @{ name = "FLIX-Setup-LAB-$labTargetVersion-x64.exe"; version = $labTargetVersion; category = 'LAB' }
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

$mismatch = New-Object System.Collections.Generic.List[string]
$seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($line in (Get-Content -LiteralPath $manifestPath)) {
    if ($line -notmatch '^([0-9A-Fa-f]{64})  (.+)$') { throw "Riga SHA256SUMS non valida: $line" }
    $want = $Matches[1].ToUpperInvariant()
    $rel = $Matches[2]
    if (-not $seen.Add($rel)) { throw "Duplicato in SHA256SUMS: $rel" }
    $full = Join-Path $bundle ($rel -replace '/', '\')
    if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { throw "File in SHA256SUMS assente: $rel" }
    $got = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash
    if ($got -ne $want) { [void]$mismatch.Add("$rel atteso=$want effettivo=$got") }
}
$bundleFiles = Get-ChildItem -LiteralPath $bundle -Recurse -File | Where-Object { $_.Name -ne 'SHA256SUMS.txt' }
foreach ($file in $bundleFiles) {
    $rel = $file.FullName.Substring($bundle.Length).TrimStart('\').Replace('\', '/')
    if (-not $seen.Contains($rel)) { throw "File bundle assente da SHA256SUMS: $rel" }
}
if ($mismatch.Count -gt 0) { throw ("SHA256SUMS mismatch: " + ($mismatch -join '; ')) }

Write-Output "LAB=$LabRoot"
Write-Output "BUNDLE=$bundle"
Write-Output "SHIP_DLL=$((Get-FileHash -LiteralPath $shipDll -Algorithm SHA256).Hash)"
Write-Output "LAB_DLL=$((Get-FileHash -LiteralPath $labDll -Algorithm SHA256).Hash)"
Write-Output "VERSION_BASELINE=$baselineVersionHash"
Write-Output "VERSION_TARGET=$targetVersionHash"
Write-Output "INPUT_PASSED=$inputPassed"
Write-Output "SHIP_TEST_INPUT=$shipCli"
Write-Output "SPARSE=$sparseHash"
Write-Output "SHA256SUMS_OK=$($seen.Count)"
