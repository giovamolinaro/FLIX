#requires -Version 5.1
# UX-01: distribuisce Assets MSIX nel payload esterno (sparse AllowExternalContent).
param(
    [Parameter(Mandatory = $true)][string]$PayloadRoot,
    [string]$AssetsSource
)
$ErrorActionPreference = 'Stop'
$payloadRoot = [IO.Path]::GetFullPath($PayloadRoot)
$dest = Join-Path $payloadRoot 'Assets'
$packaging = $PSScriptRoot
$layout = Join-Path $packaging 'msix-layout-desktop5\Assets'
if (-not (Test-Path -LiteralPath (Join-Path $layout 'storelogo.png'))) {
    & (Join-Path $packaging 'Build-MsixAppIcons.ps1') -OutputDir $layout | Out-Null
}
if ($AssetsSource) {
    & (Join-Path $packaging 'Sync-MsixAssets.ps1') -AssetsSource $AssetsSource -LayoutAssets $layout | Out-Null
} else {
    & (Join-Path $packaging 'Sync-MsixAssets.ps1') -LayoutAssets $layout | Out-Null
}
New-Item -ItemType Directory -Path $dest -Force | Out-Null
$core = @(
    'Square44x44Logo.png',
    'Square150x150Logo.png',
    'storelogo.png'
)
foreach ($name in $core) {
    $src = Join-Path $layout $name
    if (-not (Test-Path -LiteralPath $src)) { throw "Asset core assente: $name" }
    Copy-Item -LiteralPath $src -Destination (Join-Path $dest $name) -Force
}
foreach ($size in @(16, 24, 32, 48)) {
    $official = "Square44x44Logo.targetsize-$size`_altform-unplated.png"
    $legacy = "Square44x44Logo.altform-unplated_targetsize-$size.png"
    $srcOfficial = Join-Path $layout $official
    $srcLegacy = Join-Path $layout $legacy
    if (Test-Path -LiteralPath $srcOfficial) {
        Copy-Item -LiteralPath $srcOfficial -Destination (Join-Path $dest $official) -Force
        Copy-Item -LiteralPath $srcOfficial -Destination (Join-Path $dest $legacy) -Force
    }
    elseif (Test-Path -LiteralPath $srcLegacy) {
        Copy-Item -LiteralPath $srcLegacy -Destination (Join-Path $dest $legacy) -Force
        Copy-Item -LiteralPath $srcLegacy -Destination (Join-Path $dest $official) -Force
    }
    else { throw "Asset unplated $size assente nel layout." }
    foreach ($f in @((Join-Path $dest $official), (Join-Path $dest $legacy))) {
        $b = [IO.File]::ReadAllBytes($f)
        if ($b.Length -le 64) { throw "Placeholder vietato: $f" }
    }
}
Write-Output "SPARSE_EXTERNAL_ASSETS=$dest"