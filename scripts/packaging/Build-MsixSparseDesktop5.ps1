#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$LabRoot,
    [string]$PackageVersion = '1.0.2.0'
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$packaging = Join-Path $repo 'scripts\packaging'
$layoutFull = Join-Path $packaging 'msix-layout-desktop5'
if (-not (Test-Path -LiteralPath $layoutFull)) { throw 'Layout desktop5 assente.' }
& (Join-Path $packaging 'Build-MsixAppIcons.ps1') | Out-Null
$sparseRoot = Join-Path $LabRoot 'packaging\msix-sparse-desktop5'
$assets = Join-Path $sparseRoot 'Assets'
if (Test-Path -LiteralPath $sparseRoot) { Remove-Item -LiteralPath $sparseRoot -Recurse -Force }
New-Item -ItemType Directory -Path $assets -Force | Out-Null
& (Join-Path $packaging 'Transform-SparseAppxManifest.ps1') `
    -SourceManifest (Join-Path $layoutFull 'AppxManifest.xml') `
    -OutputManifest (Join-Path $sparseRoot 'AppxManifest.xml') `
    -PackageVersion $PackageVersion | Out-Null
if (-not (Test-Path -LiteralPath (Join-Path $layoutFull 'Assets\storelogo.png'))) {
    & (Join-Path $packaging 'Build-MsixAppIcons.ps1') | Out-Null
}
Get-ChildItem -LiteralPath (Join-Path $layoutFull 'Assets') -File | Copy-Item -Destination $assets -Force
if (-not (Test-Path -LiteralPath (Join-Path $assets 'storelogo.png'))) { throw 'Asset MSIX assenti nel layout desktop5.' }
$sdk = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64'
$makeappx = Join-Path $sdk 'makeappx.exe'
if (-not (Test-Path -LiteralPath $makeappx)) { throw "makeappx non trovato: $makeappx" }
$packages = Join-Path $LabRoot 'packages'
New-Item -ItemType Directory -Path $packages -Force | Out-Null
$map = Join-Path $LabRoot 'packaging\mapping-sparse-desktop5.txt'
$rows = New-Object System.Collections.Generic.List[string]
$rows.Add('[Files]')
$rows.Add('"' + (Join-Path $sparseRoot 'AppxManifest.xml') + '" "AppxManifest.xml"')
Get-ChildItem -LiteralPath $assets -File | ForEach-Object {
    $rows.Add('"' + $_.FullName + '" "Assets\' + $_.Name + '"')
}
[System.IO.File]::WriteAllLines($map, $rows, (New-Object System.Text.UnicodeEncoding $false, $true))
$msix = Join-Path $packages ('Flix.ShellModern.Candidate.06C_' + $PackageVersion + '_neutral_desktop5_sparse.msix')
$msixUnsigned = $msix -replace '\.msix$', '.unsigned.msix'
$log = Join-Path $LabRoot 'evidence\makeappx-sparse-desktop5.log'
New-Item -ItemType Directory -Path (Split-Path $log -Parent) -Force | Out-Null
if (Test-Path -LiteralPath $msix) { Remove-Item -LiteralPath $msix -Force }
cmd.exe /c "`"$makeappx`" pack /nv /o /f `"$map`" /p `"$msix`" >> `"$log`" 2>&1"
if ($LASTEXITCODE -ne 0) { Get-Content $log; throw "makeappx sparse exit $LASTEXITCODE" }
Copy-Item -LiteralPath $msix -Destination $msixUnsigned -Force
& (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'scripts\packaging\Validate-SparseMsixManifest.ps1') `
    -ManifestPath (Join-Path $sparseRoot 'AppxManifest.xml') -EvidencePath (Join-Path $LabRoot "evidence\sparse-manifest-$PackageVersion.json") | Out-Null
Copy-Item -LiteralPath (Join-Path $sparseRoot 'AppxManifest.xml') -Destination (Join-Path $LabRoot "evidence\sparse-manifest-$PackageVersion.AppxManifest.xml") -Force
$hash = (Get-FileHash -LiteralPath $msix -Algorithm SHA256).Hash
$manifestOut = Join-Path $LabRoot 'MANIFEST-SHA256-msix-sparse-desktop5.txt'
@(
    "SHA256 $($msix.Split('\')[-1]) $hash",
    "EXTERNAL_LOCATION=%LOCALAPPDATA%\\Programs\\Flix",
    "PACKAGE_FAMILY=Flix.ShellModern.Candidate.06C_xxx"
) | Set-Content -LiteralPath $manifestOut -Encoding UTF8
Write-Output "SPARSE_MSIX=$msix"
Write-Output "SHA256=$hash"