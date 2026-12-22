#requires -Version 5.1
<#
.SYNOPSIS
  Copia gli asset PNG Isolation A dal layout desktop5 nel payload LAB (sola lettura sul repository).
#>
param(
    [Parameter(Mandatory = $true)][string]$PayloadRoot,
    [string]$AssetsSource
)
$ErrorActionPreference = 'Stop'

$requiredAssets = @(
    'Square44x44Logo.png',
    'Square150x150Logo.png',
    'storelogo.png',
    'Square44x44Logo.targetsize-16_altform-unplated.png',
    'Square44x44Logo.targetsize-24_altform-unplated.png',
    'Square44x44Logo.targetsize-32_altform-unplated.png',
    'Square44x44Logo.targetsize-48_altform-unplated.png',
    'Square44x44Logo.altform-unplated_targetsize-16.png',
    'Square44x44Logo.altform-unplated_targetsize-24.png',
    'Square44x44Logo.altform-unplated_targetsize-32.png',
    'Square44x44Logo.altform-unplated_targetsize-48.png'
)

$PayloadRoot = [IO.Path]::GetFullPath($PayloadRoot)
if (-not $AssetsSource) {
    $AssetsSource = Join-Path $PSScriptRoot 'msix-layout-desktop5\Assets'
}
$AssetsSource = [IO.Path]::GetFullPath($AssetsSource)
if (-not (Test-Path -LiteralPath $AssetsSource)) {
    throw "Cartella asset sorgente assente: $AssetsSource"
}

$destDir = Join-Path $PayloadRoot 'Assets'
New-Item -ItemType Directory -Path $destDir -Force | Out-Null

foreach ($name in $requiredAssets) {
    $src = Join-Path $AssetsSource $name
    if (-not (Test-Path -LiteralPath $src)) {
        throw "Asset PNG assente: $name"
    }
    $length = (Get-Item -LiteralPath $src).Length
    if ($length -le 64) {
        throw "Asset PNG placeholder o non valido ($length byte): $name"
    }
    Copy-Item -LiteralPath $src -Destination (Join-Path $destDir $name) -Force
}