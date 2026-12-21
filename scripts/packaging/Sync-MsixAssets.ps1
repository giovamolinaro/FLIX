#requires -Version 5.1
# UX-01: asset MSIX con targetsize/altform-unplated (F trasparente) da laboratorio o branding.
param(
    [string]$AssetsSource,
    [string]$LayoutAssets
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (-not $LayoutAssets) {
    $LayoutAssets = Join-Path $PSScriptRoot 'msix-layout-desktop5\Assets'
}
if (-not $AssetsSource) {
    $AssetsSource = Join-Path $env:USERPROFILE 'Documents\Flip-Lab\FLIX-MF03-DESKTOP5-ASSETS-20261202094051'
}
if (-not (Test-Path -LiteralPath $AssetsSource)) {
    $branding = Join-Path $repo 'branding'
    & (Join-Path $branding 'preview-xf-solid.ps1') | Out-Null
    $AssetsSource = $branding
}
New-Item -ItemType Directory -Path $LayoutAssets -Force | Out-Null
$core = @('Square44x44Logo.png', 'Square150x150Logo.png', 'storelogo.png')
$copied = 0
function Resolve-AssetSource([string]$name) {
    $src = Join-Path $AssetsSource $name
    if (Test-Path -LiteralPath $src) { return $src }
    $fallback = Get-ChildItem -LiteralPath $AssetsSource -Recurse -Filter $name -File -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($fallback) { return $fallback.FullName }
    return $null
}
foreach ($name in $core) {
    $src = Resolve-AssetSource $name
    if (-not $src) { continue }
    Copy-Item -LiteralPath $src -Destination (Join-Path $LayoutAssets $name) -Force
    $b = [IO.File]::ReadAllBytes((Join-Path $LayoutAssets $name))
    if ($b.Length -le 64) { throw "Placeholder 1x1 vietato: $name" }
    $copied++
}
foreach ($size in @(16, 24, 32, 48)) {
    $official = "Square44x44Logo.targetsize-$size`_altform-unplated.png"
    $legacy = "Square44x44Logo.altform-unplated_targetsize-$size.png"
    $src = Resolve-AssetSource $official
    if (-not $src) { $src = Resolve-AssetSource $legacy }
    if (-not $src) { continue }
    Copy-Item -LiteralPath $src -Destination (Join-Path $LayoutAssets $official) -Force
    Copy-Item -LiteralPath $src -Destination (Join-Path $LayoutAssets $legacy) -Force
    foreach ($outName in @($official, $legacy)) {
        $b = [IO.File]::ReadAllBytes((Join-Path $LayoutAssets $outName))
        if ($b.Length -le 64) { throw "Placeholder 1x1 vietato: $outName" }
    }
    $copied++
}
if ($copied -lt 3) {
    & (Join-Path $PSScriptRoot 'Build-MsixAppIcons.ps1') -OutputDir $LayoutAssets | Out-Null
    $copied = (Get-ChildItem -LiteralPath $LayoutAssets -Filter '*.png' -File).Count
}
if ($copied -lt 3) { throw "Asset MSIX insufficienti da $AssetsSource (copiati $copied)." }
Write-Output "ASSETS=$LayoutAssets COPIED=$copied"