#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$OutputDir
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
& (Join-Path $repo 'branding\blue-identity\build-installer-wizard-assets.ps1') -OutputDir $OutputDir | Out-Null
$ico = Join-Path $OutputDir 'flix-installer.ico'
if (-not (Test-Path -LiteralPath $ico)) { throw 'ICO installer assente.' }
foreach ($bmp in @('flix-wizard-small.bmp', 'flix-wizard-large.bmp')) {
    if (-not (Test-Path -LiteralPath (Join-Path $OutputDir $bmp))) { throw "Asset wizard assente: $bmp" }
}
Write-Output "INSTALLER_ICO=$ico"