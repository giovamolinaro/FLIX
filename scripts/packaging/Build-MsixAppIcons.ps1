#requires -Version 5.1
param([string]$OutputDir)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$branding = Join-Path $repo 'branding'
if (-not $OutputDir) { $OutputDir = Join-Path $PSScriptRoot 'msix-layout-desktop5\Assets' }
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $branding 'IconFrames.cs') -ReferencedAssemblies System.Drawing
$sourcePath = Join-Path $branding 'blue-identity\source\FLIX-logo-4096.png'
if (-not (Test-Path -LiteralPath $sourcePath)) { throw "Sorgente Blue Identity assente: $sourcePath" }
$source = [IconFrames]::Load((Resolve-Path -LiteralPath $sourcePath))
$cropped = [IconFrames]::CropAlpha($source, 8)
$source.Dispose()
function Save-Png([System.Drawing.Bitmap]$bmp, [string]$path) {
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
}
function Save-LogoFrame([int]$size, [string]$path) {
    $pad = [Math]::Max(4, [int]($size * 0.08))
    $frame = [IconFrames]::Place($cropped, $size, $size - $pad, $true)
    Save-Png $frame $path
    $frame.Dispose()
}
foreach ($pair in @(
        @{ Size = 44; Name = 'Square44x44Logo.png' },
        @{ Size = 150; Name = 'Square150x150Logo.png' },
        @{ Size = 50; Name = 'storelogo.png' })) {
    Save-LogoFrame $pair.Size (Join-Path $OutputDir $pair.Name)
}
foreach ($size in @(16, 24, 32, 48)) {
    Save-LogoFrame $size (Join-Path $OutputDir "Square44x44Logo.targetsize-$size`_altform-unplated.png")
    Save-LogoFrame $size (Join-Path $OutputDir "Square44x44Logo.altform-unplated_targetsize-$size.png")
}
$cropped.Dispose()
foreach ($f in Get-ChildItem -LiteralPath $OutputDir -Filter '*.png') {
    if ($f.Length -le 64) { throw "Asset troppo piccolo: $($f.Name)" }
}
Write-Output "MSIX_ICONS=$OutputDir"