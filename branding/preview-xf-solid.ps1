param(
    [string]$IconPath,
    [string]$PreviewDir
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot 'IconFrames.cs') -ReferencedAssemblies System.Drawing
if (-not $IconPath) {
    $IconPath = Join-Path (Resolve-Path (Join-Path $PSScriptRoot '..\src\Flix')).Path 'flix-xf.ico'
}
if (-not $PreviewDir) { $PreviewDir = $PSScriptRoot }
$before = (Get-FileHash -LiteralPath $IconPath -Algorithm SHA256).Hash
$light = [System.Drawing.Color]::FromArgb(255, 243, 243, 243)
$dark = [System.Drawing.Color]::FromArgb(255, 32, 33, 36)
$black = [System.Drawing.Color]::FromArgb(255, 0, 0, 0)
$white = [System.Drawing.Color]::FromArgb(255, 255, 255, 255)
foreach ($size in @(16, 20, 24, 32)) {
    $frame = [IconFrames]::PngFrame($IconPath, $size)
    $inkBlack = [IconFrames]::UniformInk($frame, $black)
    $inkWhite = [IconFrames]::UniformInk($frame, $white)
    $blackPlate = Join-Path $PreviewDir ("xf-solid-black-{0}.png" -f $size)
    $whitePlate = Join-Path $PreviewDir ("xf-solid-white-{0}.png" -f $size)
    $blackAlpha = Join-Path $PreviewDir ("xf-solid-black-{0}-alpha.png" -f $size)
    $whiteAlpha = Join-Path $PreviewDir ("xf-solid-white-{0}-alpha.png" -f $size)
    [IconFrames]::SavePlate($inkBlack, $light, $blackPlate, 8)
    [IconFrames]::SavePlate($inkWhite, $dark, $whitePlate, 8)
    $inkBlack.Save($blackAlpha, [System.Drawing.Imaging.ImageFormat]::Png)
    $inkWhite.Save($whiteAlpha, [System.Drawing.Imaging.ImageFormat]::Png)
    Write-Output ("black {0} {1}" -f $size, [IconFrames]::Audit($inkBlack))
    Write-Output ("white {0} {1}" -f $size, [IconFrames]::Audit($inkWhite))
    $frame.Dispose()
    $inkBlack.Dispose()
    $inkWhite.Dispose()
}
$after = (Get-FileHash -LiteralPath $IconPath -Algorithm SHA256).Hash
if ($before -ne $after) { throw 'flix-xf.ico è stato modificato. Le anteprime non devono riscriverlo.' }
Write-Output ("ICO invariato SHA256=" + $after)
