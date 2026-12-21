param(
    [string]$OutIco,
    [string]$PreviewDir
)
# Rigenera il monogramma approvato sul tema scuro: corpo chiaro e contorno scuro.
# Non produce la coppia nera/bianca. Un ICO statico non segue il tema di Windows.
# Le anteprime a inchiostro uniforme, non registrate, sono in preview-xf-solid.ps1.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot 'IconFrames.cs') -ReferencedAssemblies System.Drawing
$sourcePath = Join-Path $PSScriptRoot 'Monogramma XF in bianco fluido.png'
if (-not $OutIco) {
    $OutIco = Join-Path (Resolve-Path (Join-Path $PSScriptRoot '..\src\Flix')).Path 'flix-xf.ico'
}
if (-not $PreviewDir) { $PreviewDir = $PSScriptRoot }
$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$source = [IconFrames]::Load((Resolve-Path -LiteralPath $sourcePath))
$cropped = [IconFrames]::CropAlpha($source, 16)
$source.Dispose()
$frames = New-Object System.Collections.Generic.List[System.Drawing.Bitmap]
foreach ($size in $sizes) {
    $frame = [IconFrames]::Monogram($cropped, $size)
    $frames.Add($frame)
    Write-Output ("xf " + [IconFrames]::Describe($frame))
}
[IconFrames]::WriteIco($OutIco, $frames)
foreach ($frame in $frames) {
    if ($frame.Width -gt 32) { continue }
    $dark = Join-Path $PreviewDir ("preview-{0}-dark.png" -f $frame.Width)
    $light = Join-Path $PreviewDir ("preview-{0}-light.png" -f $frame.Width)
    [IconFrames]::SavePlate($frame, [System.Drawing.Color]::FromArgb(255, 32, 33, 36), $dark, 8)
    [IconFrames]::SavePlate($frame, [System.Drawing.Color]::FromArgb(255, 243, 243, 243), $light, 8)
}
foreach ($frame in $frames) { $frame.Dispose() }
$cropped.Dispose()
$loaded = New-Object System.Drawing.Icon $OutIco
$probe = New-Object System.Drawing.Icon $loaded, (New-Object System.Drawing.Size 16, 16)
$bmp = $probe.ToBitmap()
Write-Output ("drawing16={0}x{1} format={2}" -f $bmp.Width, $bmp.Height, $bmp.PixelFormat)
$bmp.Dispose()
$probe.Dispose()
$loaded.Dispose()
Write-Output ("ICO=" + $OutIco + " bytes=" + (Get-Item -LiteralPath $OutIco).Length)
