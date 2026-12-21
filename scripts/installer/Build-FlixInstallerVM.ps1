#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$LabRoot,
    [string[]]$Versions = @('1.0.5.0', '1.0.6.0')
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$prev = Join-Path $env:USERPROFILE 'Documents\Flip-Lab\FLIX-MF03-INSTALLER-20261202121059'
$backup = Join-Path $LabRoot ('backup-pre-vm-' + (Get-Date -Format 'yyyyMMddHHmmss'))
New-Item -ItemType Directory -Path $backup,(Join-Path $LabRoot 'evidence'),(Join-Path $LabRoot 'output'),(Join-Path $LabRoot 'packages') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $repo 'scripts\installer\*') -Destination (Join-Path $backup 'scripts-installer') -Recurse -Force
if (Test-Path -LiteralPath $prev) {
    Copy-Item -LiteralPath (Join-Path $prev 'evidence\RAPPORTO-INSTALLER-MF03.txt') -Destination $backup -Force -ErrorAction SilentlyContinue
    foreach ($legacyVer in @('1.0.3.0', '1.0.4.0')) {
        $legacySetup = Join-Path $prev "output\FLIX-Setup-LAB-$legacyVer-x64.exe"
        $legacySparse = Join-Path $prev "packages\Flix.ShellModern.Candidate.06C_${legacyVer}_neutral_desktop5_sparse.msix"
        if (Test-Path -LiteralPath $legacySetup) { Copy-Item -LiteralPath $legacySetup -Destination (Join-Path $backup (Split-Path -Leaf $legacySetup)) -Force }
        if (Test-Path -LiteralPath $legacySparse) { Copy-Item -LiteralPath $legacySparse -Destination (Join-Path $backup (Split-Path -Leaf $legacySparse)) -Force }
    }
}
. (Join-Path $PSScriptRoot 'Get-InnoSetupCompiler.ps1')
$iscc = Get-InnoSetupCompiler
if (-not $iscc) { throw 'ISCC (Inno Setup 6/7) non trovato.' }
$isccItem = Get-Item -LiteralPath $iscc
$innoReport = [pscustomobject]@{
    path = $iscc
    fileVersion = $isccItem.VersionInfo.FileVersion
    productVersion = $isccItem.VersionInfo.ProductVersion
    authenticode = (Get-AuthenticodeSignature $isccItem.FullName).Status
}
$innoReport | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $LabRoot 'evidence\inno-toolchain.json') -Encoding UTF8
& (Join-Path $PSScriptRoot 'Package-ShipSelfContained.ps1') -LabRoot $LabRoot -EmbedPeMsixIdentity | Out-Null
& (Join-Path $PSScriptRoot 'Package-LabSelfContained.ps1') -LabRoot $LabRoot -EmbedPeMsixIdentity | Out-Null
$shipRoot = Join-Path $LabRoot 'build-ship-installer'
$labRootPayload = Join-Path $LabRoot 'build-lab-installer'
& (Join-Path $PSScriptRoot 'Verify-ShipPayloadIntegrity.ps1') -PayloadRoot $shipRoot -EvidencePath (Join-Path $LabRoot 'evidence\payload-integrity.json') | Out-Null
& (Join-Path $PSScriptRoot 'Verify-ShipPayloadIntegrity.ps1') -PayloadRoot $labRootPayload -EvidencePath (Join-Path $LabRoot 'evidence\payload-integrity-lab.json') | Out-Null
$dotnet = Join-Path $labRootPayload 'Flix.dll'
$testRoots = Join-Path $env:TEMP ('flix-lab-tests-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoots -Force | Out-Null
$env:FLIX_LAB_ROOT = $testRoots
$env:FLIX_TEST_EVIDENCE_ROOT = Join-Path $LabRoot 'evidence\isolated-input'
New-Item -ItemType Directory -Path $env:FLIX_TEST_EVIDENCE_ROOT -Force | Out-Null
$labPub = Join-Path $repo 'src\Flix\bin-lab\Release\win-x64'
if (-not (Test-Path -LiteralPath (Join-Path $labPub 'Flix.dll'))) {
    & dotnet publish (Join-Path $repo 'src\Flix\Flix.csproj') -c Release -r win-x64 -p:FlixLabBuild=true -p:TreatWarningsAsErrors=true -o $labPub --no-restore 2>&1 | Out-Null
    & dotnet restore (Join-Path $repo 'src\Flix\Flix.csproj') --configfile (Join-Path $repo 'NuGet.Config') -r win-x64 2>&1 | Out-Null
    & dotnet publish (Join-Path $repo 'src\Flix\Flix.csproj') -c Release -r win-x64 -p:FlixLabBuild=true -p:TreatWarningsAsErrors=true -o $labPub 2>&1 | Out-Null
}
if (-not (Test-Path -LiteralPath (Join-Path $labPub 'Flix.exe'))) {
    & dotnet publish (Join-Path $repo 'src\Flix\Flix.csproj') -c Release -r win-x64 -p:FlixLabBuild=true -p:TreatWarningsAsErrors=true -o $labPub 2>&1 | Out-Null
}
$labExe = Join-Path $labPub 'Flix.exe'
& $labExe --test-input --evidence $env:FLIX_TEST_EVIDENCE_ROOT 2>&1 | Out-Null
$inputJson = Join-Path $env:FLIX_TEST_EVIDENCE_ROOT 'logs\input-tests.json'
$fvTests = @{}
$inputSummary = @{ pass = 0; fail = 0; fails = @(); host = 'Flix.exe' }
if (Test-Path -LiteralPath $inputJson) {
    $j = Get-Content -LiteralPath $inputJson -Raw | ConvertFrom-Json
    foreach ($p in $j.checks.PSObject.Properties) {
        if ($p.Value) { $inputSummary.pass++ } else { $inputSummary.fail++; $inputSummary.fails += $p.Name }
    }
    foreach ($name in @('setup_extension_classes_40','setup_extension_classes_foreign_preserved','setup_extension_classes_uninstall_rollback')) {
        $fvTests[$name] = [bool]$j.checks.$name
    }
    Copy-Item -LiteralPath $inputJson -Destination (Join-Path $LabRoot 'evidence\input-tests-lab-exe.json') -Force
    $priorFailJson = Join-Path $env:LOCALAPPDATA 'Flix\logs\input-tests.json'
    $tempCand = Join-Path $env:TEMP 'flix-mf03-ev-865176601\input-tests.json'
    if (Test-Path -LiteralPath $tempCand) { $priorFailJson = $tempCand }
    if ((Test-Path -LiteralPath $priorFailJson) -and -not (Test-Path -LiteralPath $priorFailJson -PathType Container)) {
        $prior = Get-Content -LiteralPath $priorFailJson -Raw | ConvertFrom-Json
        $priorFails = @($prior.checks.PSObject.Properties | Where-Object { -not $_.Value } | ForEach-Object { $_.Name })
        [pscustomobject]@{
            priorSource = $priorFailJson
            priorFails = $priorFails
            resolution = 'menu_retired_process_exits e menu_concurrent_processes richiedono Environment.ProcessPath=Flix.exe; run precedente via dotnet Flix.dll'
            currentFails = $inputSummary.fails
        } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $LabRoot 'evidence\input-tests-fail-resolution.json') -Encoding UTF8
    }
}
$inputSummary | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $LabRoot 'evidence\input-tests-summary.json') -Encoding UTF8
$bundle = Join-Path $LabRoot 'bundle-vm'
if (Test-Path -LiteralPath $bundle) { Remove-Item -LiteralPath $bundle -Recurse -Force }
New-Item -ItemType Directory -Path $bundle -Force | Out-Null
$manifestLines = New-Object System.Collections.Generic.List[string]
foreach ($ver in $Versions) {
    & (Join-Path $repo 'scripts\packaging\Build-MsixSparseDesktop5.ps1') -LabRoot $LabRoot -PackageVersion $ver | Out-Null
    $sparse = Join-Path $LabRoot 'packages' ("Flix.ShellModern.Candidate.06C_{0}_neutral_desktop5_sparse.msix" -f $ver)
    $signEv = Join-Path $LabRoot "evidence\sparse-sign-$ver.json"
    $signOut = & (Join-Path $PSScriptRoot 'Sign-SparseMsixLab.ps1') -MsixPath $sparse 2>&1
    ($signOut | Out-String).Trim() | Set-Content -LiteralPath $signEv -Encoding UTF8
    & (Join-Path $repo 'scripts\packaging\Validate-SparseMsixManifest.ps1') -MsixPath $sparse -EvidencePath (Join-Path $LabRoot "evidence\sparse-msix-packaged-$ver.json") | Out-Null
    $staging = Join-Path $LabRoot ("installer-staging-$ver")
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
    New-Item -ItemType Directory -Path (Join-Path $staging 'packages') -Force | Out-Null
    $labPay = Join-Path $LabRoot 'build-lab-installer'
    Copy-Item -LiteralPath $labPay -Destination (Join-Path $staging 'payload') -Recurse -Force
    Copy-Item -LiteralPath $sparse -Destination (Join-Path $staging 'packages') -Force
    $scriptDest = Join-Path $staging 'payload\scripts'
    New-Item -ItemType Directory -Path $scriptDest -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Register-FlixSparsePackage.ps1') -Destination $scriptDest -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Unregister-FlixSparsePackage.ps1') -Destination $scriptDest -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FLIX-Setup-LAB.iss') -Destination $staging -Force
    $pkgName = Split-Path -Leaf $sparse
    $outName = "FLIX-Setup-LAB-$ver-x64"
    $outDir = Join-Path $LabRoot 'output'
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
    Push-Location $staging
    try {
        $issFile = Join-Path $staging 'FLIX-Setup-LAB.iss'
        & $iscc "/DMyAppVersion=$ver" "/DMySparsePackage=$pkgName" "/DMyOutputBaseFilename=$outName" "/O$outDir" "/F$outName" $issFile
        if ($LASTEXITCODE -ne 0) { throw "ISCC fallito per $ver" }
    }
    finally { Pop-Location }
    $setupExe = Join-Path $outDir "$outName.exe"
    $setupHash = (Get-FileHash -LiteralPath $setupExe -Algorithm SHA256).Hash
    $sparseHash = (Get-FileHash -LiteralPath $sparse -Algorithm SHA256).Hash
    Copy-Item -LiteralPath $setupExe -Destination (Join-Path $bundle (Split-Path -Leaf $setupExe)) -Force
    Copy-Item -LiteralPath $sparse -Destination (Join-Path $bundle (Split-Path -Leaf $sparse)) -Force
  $unsigned = $sparse -replace '\.msix$', '.unsigned.msix'
    if (Test-Path -LiteralPath $unsigned) {
        Copy-Item -LiteralPath $unsigned -Destination (Join-Path $bundle (Split-Path -Leaf $unsigned)) -Force
        $manifestLines.Add('SHA256 ' + (Split-Path -Leaf $unsigned) + ' ' + (Get-FileHash -LiteralPath $unsigned -Algorithm SHA256).Hash)
    }
    $manifestLines.Add("SHA256 $outName.exe $setupHash")
    $manifestLines.Add("SHA256 $pkgName $sparseHash")
}
$payloadHash = (Get-FileHash -LiteralPath (Join-Path $labRootPayload 'Flix.dll') -Algorithm SHA256).Hash
$manifestLines.Add("SHA256 Flix-LAB.dll $payloadHash")
$shipHash = (Get-FileHash -LiteralPath (Join-Path $shipRoot 'Flix.dll') -Algorithm SHA256).Hash
$manifestLines.Add("SHA256 Flix-SHIP.dll $shipHash")
$manifestPath = Join-Path $bundle 'MANIFEST-SHA256-bundle-vm.txt'
$manifestLines | Set-Content -LiteralPath $manifestPath -Encoding UTF8
@"
FLIX — Bundle collaudo VM (MF03 installer LAB)
============================================
Versioni MSIX: $($Versions -join ', ')
Certificato LAB thumbprint: 16B8325FB634A9C5F497E7159531B8EED4CB3239
Subject: CN=FLIX-LAB-06C-CANDIDATE (catena non trusted su host di build per scelta progettuale)

Identita MSIX: Name=Flix.ShellModern.Candidate.06C Application Id=FlixShellModern06C Publisher=CN=FLIX-LAB-06C-CANDIDATE
Payload PE: assembly name=Flix (app.manifest), asInvoker; install dir %LOCALAPPDATA%\Programs\Flix

Collaudo suggerito (VM):
1) Installare FLIX-Setup-LAB-1.0.5.0-x64.exe (utente, senza elevazione).
2) Verificare menu contestuale e classi .md / .markdown.
3) Eseguire aggiornamento con FLIX-Setup-LAB-1.0.6.0-x64.exe (stessi binari, ciclo versione sparse).
4) Personalizza menu contestuale FLIX nel menu principale (UX-03).
5) Disinstallare; rispondere NO/YES alla rimozione dati e motori.

Registrazione sparse (riferimento): Add-AppxPackage -Path <msix> -ExternalLocation <InstallDir>

NOTA: Installer EXE non firmati; solo MSIX sparse firmati LAB.
"@ | Set-Content -LiteralPath (Join-Path $bundle 'ISTRUZIONI-COLLAUDO-VM.txt') -Encoding UTF8
[pscustomobject]@{
    fv020 = $fvTests
    inputTests = $inputSummary
    bundle = $bundle
    lab = $LabRoot
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $LabRoot 'evidence\build-vm-summary.json') -Encoding UTF8
Write-Output "BUNDLE=$bundle"
Write-Output "LAB=$LabRoot"