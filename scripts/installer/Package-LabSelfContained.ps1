#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$LabRoot,
    [string]$ComDll,
    [string]$PeMsixPublisher,
    [string]$PeMsixPackageName,
    [string]$PeMsixApplicationId,
    [switch]$EmbedPeMsixIdentity
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$project = Join-Path $repo 'src\Flix\Flix.csproj'
$contractPath = Join-Path $repo 'contracts\sparse-package-desktop5.json'
if ($EmbedPeMsixIdentity -or ($PeMsixApplicationId -and -not $PeMsixPublisher)) {
    if (-not (Test-Path -LiteralPath $contractPath)) { throw "Contratto sparse assente: $contractPath" }
    $contract = Get-Content -LiteralPath $contractPath -Raw | ConvertFrom-Json
    $id = $contract.peMsixIdentity
    if (-not $id) { throw 'peMsixIdentity assente nel contratto sparse.' }
    if (-not $PeMsixPublisher) { $PeMsixPublisher = [string]$id.publisher }
    if (-not $PeMsixPackageName) { $PeMsixPackageName = [string]$id.packageName }
    if (-not $PeMsixApplicationId) { $PeMsixApplicationId = [string]$id.applicationId }
}
$publish = Join-Path $LabRoot 'publish-lab-sc'
if (Test-Path -LiteralPath $publish) { Remove-Item -LiteralPath $publish -Recurse -Force }
New-Item -ItemType Directory -Path $publish -Force | Out-Null
$manifestDir = Join-Path $LabRoot 'evidence'
New-Item -ItemType Directory -Path $manifestDir -Force | Out-Null
$generatedManifest = Join-Path $manifestDir 'pe-application-lab.manifest'
$baseManifest = Join-Path $repo 'src\Flix\app.manifest'
& (Join-Path $PSScriptRoot 'Write-PeApplicationManifest.ps1') `
    -BaseManifest $baseManifest `
    -OutputPath $generatedManifest `
    -Publisher $PeMsixPublisher `
    -PackageName $PeMsixPackageName `
    -ApplicationId $PeMsixApplicationId | Out-Null
$publishArgs = @(
    'publish', $project, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
    '-o', $publish, '-p:FlixLabBuild=true', '-p:TreatWarningsAsErrors=true',
    '-p:PublishSingleFile=false', '-p:PublishTrimmed=false',
    ('-p:ApplicationManifest=' + $generatedManifest)
)
Push-Location $repo
try {
    & dotnet restore $project --configfile (Join-Path $repo 'NuGet.Config') --locked-mode -r win-x64
    if ($LASTEXITCODE -ne 0) { throw 'Restore fallito.' }
    & dotnet @publishArgs --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Publish LAB self-contained fallito.' }
}
finally { Pop-Location }
if (-not (Test-Path -LiteralPath (Join-Path $publish 'coreclr.dll'))) {
    throw 'Publish LAB non self-contained: coreclr.dll assente.'
}
Set-Content -LiteralPath (Join-Path $publish '.flix-lab-fault-enabled') -Value 'flix-lab-fault/1' -Encoding ASCII -NoNewline
$flixExe = Join-Path $publish 'Flix.exe'
& (Join-Path $PSScriptRoot 'Verify-PeEmbeddedManifest.ps1') `
    -FlixExe $flixExe `
    -ExpectedPublisher $PeMsixPublisher `
    -ExpectedPackageName $PeMsixPackageName `
    -ExpectedApplicationId $PeMsixApplicationId `
    -EvidencePath (Join-Path $manifestDir 'pe-embedded-publish-lab-sc.json') | Out-Null
if (-not $ComDll) { $ComDll = Join-Path $repo 'native\build\FlixShellModern06A.dll' }
if (-not (Test-Path -LiteralPath $ComDll)) {
    $seed = Join-Path $env:USERPROFILE 'Documents\Flip-Lab\FLIX-MF03-HF01-20261202101500\build\FlixShellModern06A.dll'
    if (Test-Path -LiteralPath $seed) { $ComDll = $seed }
}
if (Test-Path -LiteralPath $ComDll) {
    Copy-Item -LiteralPath $ComDll -Destination (Join-Path $publish 'FlixShellModern06A.dll') -Force
}
Copy-Item -LiteralPath (Join-Path $repo 'LICENSE'),(Join-Path $repo 'THIRD_PARTY_NOTICES.md') -Destination $publish -Force
& (Join-Path $repo 'scripts\packaging\Copy-SparseExternalAssets.ps1') -PayloadRoot $publish | Out-Null
$lab = Join-Path $LabRoot 'build-lab-installer'
if (Test-Path -LiteralPath $lab) { Remove-Item -LiteralPath $lab -Recurse -Force }
& (Join-Path $repo 'scripts\Package-M7Build.ps1') -Output $lab -SourceBuild $publish -BuildLabel 'build-installer-mf03'
$flixLab = Join-Path $lab 'Flix.exe'
& (Join-Path $PSScriptRoot 'Verify-PeEmbeddedManifest.ps1') `
    -FlixExe $flixLab `
    -ExpectedPublisher $PeMsixPublisher `
    -ExpectedPackageName $PeMsixPackageName `
    -ExpectedApplicationId $PeMsixApplicationId `
    -EvidencePath (Join-Path $manifestDir 'pe-embedded-build-lab-installer.json') | Out-Null
$shipDll = Join-Path $LabRoot 'build-ship-installer\Flix.dll'
$labDll = Join-Path $lab 'Flix.dll'
if (Test-Path -LiteralPath $shipDll) {
    $hShip = (Get-FileHash -LiteralPath $shipDll -Algorithm SHA256).Hash
    $hLab = (Get-FileHash -LiteralPath $labDll -Algorithm SHA256).Hash
    if ($hShip -eq $hLab) {
        throw 'Isolamento LAB/SHIP fallito: Flix.dll ha lo stesso SHA256 in ship e lab.'
    }
    [pscustomobject]@{
        shipFlixDllSha256 = $hShip
        labFlixDllSha256  = $hLab
        labMarkerPresent  = Test-Path -LiteralPath (Join-Path $lab '.flix-lab-fault-enabled')
        isolated          = $true
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $manifestDir 'lab-ship-payload-isolation.json') -Encoding UTF8
}
$fileCount = (Get-ChildItem -LiteralPath $lab -Recurse -File).Count
Write-Output "LAB=$lab"
Write-Output "FILE_COUNT=$fileCount"
Write-Output "MANIFEST=$(Join-Path $lab 'MANIFEST-SHA256-build-installer-mf03.txt')"