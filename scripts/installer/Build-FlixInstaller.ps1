#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$LabRoot,
    [string]$PackageVersion = '1.0.2.0'
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$backup = Join-Path $LabRoot ('backup-pre-installer-' + (Get-Date -Format 'yyyyMMddHHmmss'))
New-Item -ItemType Directory -Path $backup -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $repo 'src\Flix\Flix.csproj') -Destination $backup -Force
& (Join-Path $PSScriptRoot 'Package-ShipSelfContained.ps1') -LabRoot $LabRoot | Out-Null
$ship = Join-Path $LabRoot 'build-ship-installer'
& (Join-Path $repo 'scripts\packaging\Build-MsixSparseDesktop5.ps1') -LabRoot $LabRoot -PackageVersion $PackageVersion | Out-Null
$sparse = Join-Path $LabRoot 'packages' ('Flix.ShellModern.Candidate.06C_' + $PackageVersion + '_x64_desktop5_sparse.msix')
& (Join-Path $PSScriptRoot 'Register-FlixSparsePackage.ps1') -SparseMsix $sparse -ExternalRoot $ship -Simulate | Out-Null
$staging = Join-Path $LabRoot 'installer-staging'
if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
New-Item -ItemType Directory -Path $staging -Force | Out-Null
Copy-Item -LiteralPath $ship -Destination (Join-Path $staging 'payload') -Recurse -Force
New-Item -ItemType Directory -Path (Join-Path $staging 'packages') -Force | Out-Null
Copy-Item -LiteralPath $sparse -Destination (Join-Path $staging 'packages') -Force
Copy-Item -LiteralPath (Join-Path $repo 'contracts\engine-catalog.json') -Destination (Join-Path $staging 'payload\contracts') -Force
$scriptDest = Join-Path $staging 'payload\scripts'
New-Item -ItemType Directory -Path $scriptDest -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Register-FlixSparsePackage.ps1') -Destination $scriptDest -Force
$iss = Join-Path $PSScriptRoot 'FLIX-Setup.iss'
Copy-Item -LiteralPath $iss -Destination (Join-Path $staging 'FLIX-Setup.iss') -Force
. (Join-Path $PSScriptRoot 'Get-InnoSetupCompiler.ps1')
$iscc = Get-InnoSetupCompiler
$setupExe = Join-Path $LabRoot 'output\FLIX-Setup.exe'
New-Item -ItemType Directory -Path (Split-Path $setupExe -Parent) -Force | Out-Null
if ($iscc) {
    Push-Location $staging
    try {
        & $iscc '/O'+(Split-Path $setupExe -Parent) '/F'+( [IO.Path]::GetFileNameWithoutExtension($setupExe) ) $iss
        if ($LASTEXITCODE -ne 0) { throw 'ISCC fallito.' }
    }
    finally { Pop-Location }
    Write-Output "SETUP_EXE=$setupExe"
}
else {
    $note = Join-Path $LabRoot 'evidence\INNO_SETUP_PREREQUISITE.txt'
    @(
        'Inno Setup 6 non installato su questo host.',
        'Sorgenti pronte in: ' + $staging,
        'Compilare con: ISCC.exe FLIX-Setup.iss'
    ) | Set-Content -LiteralPath $note -Encoding UTF8
    Write-Output "SETUP_EXE=BLOCKED (Inno Setup assente)"
    Write-Output "STAGING=$staging"
}
Write-Output "LAB=$LabRoot"