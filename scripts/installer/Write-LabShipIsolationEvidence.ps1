#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$LabRoot,
    [Parameter(Mandatory = $true)][string]$BundleDir
)
$ErrorActionPreference = 'Stop'
$ship = Join-Path $LabRoot 'build-ship-installer'
$lab = Join-Path $LabRoot 'build-lab-installer'
foreach ($p in @($ship, $lab)) {
    if (-not (Test-Path -LiteralPath (Join-Path $p 'Flix.dll'))) { throw "Payload assente: $p" }
}
$evidence = [pscustomobject]@{
    utc               = (Get-Date).ToUniversalTime().ToString('O')
    shipFlixDllSha256 = (Get-FileHash -LiteralPath (Join-Path $ship 'Flix.dll') -Algorithm SHA256).Hash
    shipFlixExeSha256 = (Get-FileHash -LiteralPath (Join-Path $ship 'Flix.exe') -Algorithm SHA256).Hash
    labFlixDllSha256  = (Get-FileHash -LiteralPath (Join-Path $lab 'Flix.dll') -Algorithm SHA256).Hash
    labFlixExeSha256  = (Get-FileHash -LiteralPath (Join-Path $lab 'Flix.exe') -Algorithm SHA256).Hash
    labFaultMarker    = Test-Path -LiteralPath (Join-Path $lab '.flix-lab-fault-enabled')
    shipFaultMarker   = Test-Path -LiteralPath (Join-Path $ship '.flix-lab-fault-enabled')
    hashesDistinct    = $false
    markerOnlyOnLab   = $false
}
$evidence.hashesDistinct = $evidence.shipFlixDllSha256 -ne $evidence.labFlixDllSha256
$evidence.markerOnlyOnLab = $evidence.labFaultMarker -and -not $evidence.shipFaultMarker
if (-not $evidence.hashesDistinct) { throw 'SHA256 Flix.dll identico tra SHIP e LAB.' }
if (-not $evidence.markerOnlyOnLab) { throw 'Marker LAB-FAULT assente o presente anche su SHIP.' }
$out = Join-Path $BundleDir 'lab-ship-payload-isolation.json'
$evidence | ConvertTo-Json | Set-Content -LiteralPath $out -Encoding UTF8
Copy-Item -LiteralPath (Join-Path $LabRoot 'evidence\lab-ship-payload-isolation.json') -Destination (Join-Path $LabRoot 'evidence\lab-ship-payload-isolation.json') -Force -ErrorAction SilentlyContinue
Write-Output $out