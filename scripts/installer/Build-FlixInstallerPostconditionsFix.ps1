#requires -Version 5.1
param(
    [string]$LabRoot = $(Join-Path (Join-Path $env:USERPROFILE 'Documents\Flip-Lab') ('FLIX-MF03-POSTCONDITIONSFIX-' + (Get-Date -Format 'yyyyMMddHHmmss'))),
    [string]$PreviousLab = $(Join-Path $env:USERPROFILE 'Documents\Flip-Lab\FLIX-MF03-ROLLBACKFIX-20261209154951')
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
if (-not $iscc) { throw 'ISCC assente' }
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
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FLIX-Setup-LAB.iss') -Destination $staging -Force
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
    $regText = Get-Content -LiteralPath (Join-Path $scriptDest 'Register-FlixSparsePackage.ps1') -Raw
    [pscustomobject]@{
        setup = $SetupVersion
        category = $Category
        distributionSha256 = $distSha
        distributionFileCount = $files.Count
        payloadVersion = (Get-Content -LiteralPath (Join-Path $staging 'payload\flix-package-version.txt') -Raw)
        registerHasSparseFault = $regText.Contains('FLIX_BLOCK_SPARSE_REGISTER')
        payloadFlixDllSha256 = (Get-FileHash -LiteralPath (Join-Path $PayloadRoot 'Flix.dll') -Algorithm SHA256).Hash
        versionFileSha256 = (Get-FileHash -LiteralPath (Join-Path $staging 'payload\flix-package-version.txt') -Algorithm SHA256).Hash
        setupExeSha256 = (Get-FileHash -LiteralPath $setupExe -Algorithm SHA256).Hash
        uninstallRegistryKeyTemplate = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}_is1'
    } | ConvertTo-Json -Compress | Add-Content (Join-Path $LabRoot 'evidence\version-map.jsonl')
    return $setupExe
}

Invoke-FlixInnoStage -SetupVersion '1.0.23.0' -PayloadRoot $ship -OutputBaseName 'FLIX-Setup-1.0.23.0-x64' -Category 'SHIP' | Out-Null
Invoke-FlixInnoStage -SetupVersion '1.0.23.0' -PayloadRoot $labPayload -OutputBaseName 'FLIX-Setup-LAB-1.0.23.0-x64' -Category 'LAB-FAULT' | Out-Null
Invoke-FlixInnoStage -SetupVersion '1.0.24.0' -PayloadRoot $labPayload -OutputBaseName 'FLIX-Setup-LAB-1.0.24.0-x64' -Category 'LAB-FAULT' | Out-Null

$shipExe = Join-Path $ship 'Flix.exe'
$shipProbe = Join-Path $LabRoot 'evidence\ship-cli-probe'
New-Item -ItemType Directory -Path $shipProbe -Force | Out-Null
$env:FLIX_TEST_EVIDENCE_ROOT = $shipProbe
$shipProc = Start-Process -FilePath $shipExe -ArgumentList @('--test-input', '--evidence', $shipProbe) -Wait -PassThru -WindowStyle Hidden
$shipCli = $shipProc.ExitCode
if ($shipCli -ne 2) { throw "SHIP ha accettato --test-input (exit $shipCli)." }

function Export-PayloadInventory([string]$Root, [string]$OutFile) {
    $rows = Get-ChildItem -LiteralPath $Root -Recurse -File | ForEach-Object {
        [pscustomobject]@{
            relative = $_.FullName.Substring($Root.Length).TrimStart('\').Replace('\', '/')
            sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
            bytes = $_.Length
        }
    }
    $rows | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath $OutFile -Encoding UTF8
}
Export-PayloadInventory $ship (Join-Path $bundle 'installer-payload-inventory-ship.json')
Export-PayloadInventory $labPayload (Join-Path $bundle 'installer-payload-inventory-lab.json')
Export-PayloadInventory $labPayload (Join-Path $bundle 'installer-payload-inventory-lab-target.json')

$artifacts = @(
    (Join-Path $LabRoot 'output\FLIX-Setup-1.0.23.0-x64.exe'),
    (Join-Path $LabRoot 'output\FLIX-Setup-LAB-1.0.23.0-x64.exe'),
    (Join-Path $LabRoot 'output\FLIX-Setup-LAB-1.0.24.0-x64.exe'),
    $sparse
)
foreach ($artifact in $artifacts) {
    if (-not (Test-Path -LiteralPath $artifact)) { throw "Artefatto assente: $artifact" }
    Copy-Item -LiteralPath $artifact -Destination $bundle -Force
}
if (Test-Path -LiteralPath $unsigned) { Copy-Item -LiteralPath $unsigned -Destination $bundle -Force }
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
    @{ name = 'FLIX-Setup-1.0.23.0-x64.exe'; version = '1.0.23.0'; category = 'SHIP' },
    @{ name = 'FLIX-Setup-LAB-1.0.23.0-x64.exe'; version = '1.0.23.0'; category = 'LAB' },
    @{ name = 'FLIX-Setup-LAB-1.0.24.0-x64.exe'; version = '1.0.24.0'; category = 'LAB' }
) | ForEach-Object {
    $path = Join-Path $bundle $_.name
    [pscustomobject]@{ name = $_.name; version = $_.version; category = $_.category; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
}
$candidates | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $bundle 'installer-candidates.json') -Encoding UTF8
Copy-Item -LiteralPath (Join-Path $bundle 'installer-candidates.json') -Destination (Join-Path $LabRoot 'evidence\installer-candidates.json') -Force

Write-Output "LAB=$LabRoot"
Write-Output "BUNDLE=$bundle"
Write-Output "SHIP_DLL=$((Get-FileHash -LiteralPath $shipDll -Algorithm SHA256).Hash)"
Write-Output "LAB_DLL=$((Get-FileHash -LiteralPath $labDll -Algorithm SHA256).Hash)"