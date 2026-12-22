#requires -Version 5.1
<#
.SYNOPSIS
  Prepara la cartella bundle-vm nel laboratorio per collaudo VM (non distribuzione pubblica).
#>
param(
    [Parameter(Mandatory = $true)][string]$LabRoot,
    [string]$SignedMsixPath,
    [string]$CertificatePath,
    [string]$PackageVersion = '1.0.3.0'
)
$ErrorActionPreference = 'Stop'
$packageName = 'Flix.FullMsix.IsolationA.Lab219'
$msixFileName = $packageName + '_' + $PackageVersion + '_x64.msix'
$LabRoot = [IO.Path]::GetFullPath($LabRoot)
$packagesDir = Join-Path $LabRoot 'packages'
$bundleVm = Join-Path $LabRoot 'bundle-vm'
New-Item -ItemType Directory -Path $bundleVm -Force | Out-Null

if (-not $SignedMsixPath) {
    $SignedMsixPath = Join-Path $packagesDir $msixFileName
}
if (-not (Test-Path -LiteralPath $SignedMsixPath)) {
    throw "MSIX firmato assente: $SignedMsixPath"
}
Copy-Item -LiteralPath $SignedMsixPath -Destination (Join-Path $bundleVm $msixFileName) -Force

if ($CertificatePath) {
    if (-not (Test-Path -LiteralPath $CertificatePath)) { throw "Certificato assente: $CertificatePath" }
    $cerDest = Join-Path $bundleVm 'FLIX-LAB-06C-CANDIDATE.cer'
    Copy-Item -LiteralPath $CertificatePath -Destination $cerDest -Force
}

$instr = @(
    'Bundle LAB Full MSIX Isolation A — collaudo VM (NON distribuzione pubblica).',
    '',
    'Contenuto:',
    "  - $msixFileName",
    '  - FLIX-LAB-06C-CANDIDATE.cer (se fornito con -CertificatePath)',
    '',
    'Installazione: sideload con certificato LAB nel trusted people/root della VM di test.',
    "LabRoot=$LabRoot"
)
$instrPath = Join-Path $bundleVm 'ISTRUZIONI-BUNDLE-VM.md'
[System.IO.File]::WriteAllLines($instrPath, $instr, (New-Object System.Text.UTF8Encoding $false))

$manifestLines = New-Object System.Collections.Generic.List[string]
$bundleMsix = Join-Path $bundleVm $msixFileName
$h = (Get-FileHash -LiteralPath $bundleMsix -Algorithm SHA256).Hash
$s = (Get-Item -LiteralPath $bundleMsix).Length
$manifestLines.Add("$h  $s  $msixFileName")
$cerInBundle = Join-Path $bundleVm 'FLIX-LAB-06C-CANDIDATE.cer'
if (Test-Path -LiteralPath $cerInBundle) {
    $hc = (Get-FileHash -LiteralPath $cerInBundle -Algorithm SHA256).Hash
    $sc = (Get-Item -LiteralPath $cerInBundle).Length
    $manifestLines.Add("$hc  $sc  FLIX-LAB-06C-CANDIDATE.cer")
}
$hi = (Get-FileHash -LiteralPath $instrPath -Algorithm SHA256).Hash
$si = (Get-Item -LiteralPath $instrPath).Length
$manifestLines.Add("$hi  $si  ISTRUZIONI-BUNDLE-VM.md")
[System.IO.File]::WriteAllLines((Join-Path $bundleVm 'MANIFEST-SHA256.txt'), $manifestLines, (New-Object System.Text.UTF8Encoding $false))

Write-Output "BUNDLE_VM=$bundleVm"
Write-Output "MSIX=$bundleMsix"