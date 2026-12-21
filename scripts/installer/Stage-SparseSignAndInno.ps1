#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$LabRoot,
    [Parameter(Mandatory = $true)][string]$SetupVersion,
    [Parameter(Mandatory = $true)][string]$SparseVersion
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$pkg = "Flix.ShellModern.Candidate.06C_${SparseVersion}_neutral_desktop5_sparse.msix"
$msix = Join-Path $LabRoot "packages\$pkg"
if (-not (Test-Path -LiteralPath $msix)) {
    & (Join-Path $repo 'scripts\packaging\Build-MsixSparseDesktop5.ps1') -LabRoot $LabRoot -PackageVersion $SparseVersion | Out-Null
}
$unsigned = $msix -replace '\.msix$', '.unsigned.msix'
if (-not (Test-Path -LiteralPath $unsigned)) {
    Copy-Item -LiteralPath $msix -Destination $unsigned -Force
}
$signed = $false
try {
    & (Join-Path $PSScriptRoot 'Sign-SparseMsixLab.ps1') -MsixPath $msix | Out-Null
    $signed = $true
}
catch {
    Write-Warning "Firma sparse $SparseVersion non eseguita: $($_.Exception.Message)"
}
. (Join-Path $PSScriptRoot 'Get-InnoSetupCompiler.ps1')
$iscc = Get-InnoSetupCompiler
if (-not $iscc) { throw 'ISCC assente' }
$ship = Join-Path $LabRoot 'build-ship-installer'
$staging = Join-Path $LabRoot "installer-staging-$SetupVersion"
if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $staging 'packages') -Force | Out-Null
Copy-Item -LiteralPath $ship -Destination (Join-Path $staging 'payload') -Recurse -Force
Copy-Item -LiteralPath $msix -Destination (Join-Path $staging 'packages') -Force
$scriptDest = Join-Path $staging 'payload\scripts'
New-Item -ItemType Directory -Path $scriptDest -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Register-FlixSparsePackage.ps1'),(Join-Path $PSScriptRoot 'Unregister-FlixSparsePackage.ps1') -Destination $scriptDest -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FLIX-Setup-LAB.iss') -Destination $staging -Force
& (Join-Path $PSScriptRoot 'Prepare-InstallerBranding.ps1') -OutputDir (Join-Path $staging 'branding') | Out-Null
$outName = "FLIX-Setup-LAB-$SetupVersion-x64"
Push-Location $staging
try {
    & $iscc "/DMyAppVersion=$SetupVersion" "/DMySparsePackage=$pkg" "/DMyOutputBaseFilename=$outName" "/O$LabRoot\output" "/F$outName" 'FLIX-Setup-LAB.iss'
    if ($LASTEXITCODE -ne 0) { throw "ISCC $SetupVersion" }
}
finally { Pop-Location }
[pscustomobject]@{ setup = $SetupVersion; sparse = $pkg; sparseSigned = $signed; setupExe = Join-Path $LabRoot "output\$outName.exe" } | Write-Output