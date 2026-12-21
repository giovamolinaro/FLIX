param(
    [string]$IconDir,
    [string]$PreviewPath
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot 'IconFrames.cs') -ReferencedAssemblies System.Drawing
if (-not $IconDir) {
    $IconDir = (Resolve-Path (Join-Path $PSScriptRoot '..\src\Flix')).Path
}
if (-not $PreviewPath) {
    $PreviewPath = Join-Path $PSScriptRoot 'preview-menu-compare.png'
}
$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$files = Get-ChildItem -LiteralPath $IconDir -Filter 'flix-menu-*-premium-v2.ico' | Sort-Object Name
if ($files.Count -ne 31) { throw ("Attese 31 icone premium, trovate " + $files.Count) }

$light = [System.Drawing.Color]::FromArgb(255, 243, 243, 243)
$dark = [System.Drawing.Color]::FromArgb(255, 32, 33, 36)
$scale = 4
$cell = 24 * $scale
$gap = 6
$labelW = 78
$cols = 12
$header = 36
$rowH = $cell + $gap
$boardW = $labelW + $cols * ($cell + $gap) + $gap
$boardH = $header + $files.Count * $rowH + $gap
$board = New-Object System.Drawing.Bitmap $boardW, $boardH, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [System.Drawing.Graphics]::FromImage($board)
$graphics.Clear([System.Drawing.Color]::FromArgb(255, 250, 250, 250))
$graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
$font = New-Object System.Drawing.Font 'Segoe UI', 8
$smallFont = New-Object System.Drawing.Font 'Segoe UI', 7
$headers = @(
    '16 prima chiaro','16 prima scuro','16 nuova chiaro','16 nuova scuro',
    '20 prima chiaro','20 prima scuro','20 nuova chiaro','20 nuova scuro',
    '24 prima chiaro','24 prima scuro','24 nuova chiaro','24 nuova scuro'
)
for ($col = 0; $col -lt $headers.Count; $col++) {
    $x = $labelW + $gap + $col * ($cell + $gap)
    $graphics.DrawString($headers[$col], $smallFont, [System.Drawing.Brushes]::Black, $x, 4)
}

$row = 0
foreach ($file in $files) {
    $master = [IconFrames]::LargestFrame($file.FullName)
    $cropped = [IconFrames]::CropAlpha($master, 16)
    $master.Dispose()
    $frames = @{}
    $ordered = New-Object System.Collections.Generic.List[System.Drawing.Bitmap]
    $previous = @{}
    foreach ($size in $sizes) {
        if ($size -le 24) {
            $previous[$size] = [IconFrames]::PngFrame($file.FullName, $size)
            $frame = [IconFrames]::MenuSmall($cropped, $size)
        } else {
            $frame = [IconFrames]::PngFrame($file.FullName, $size)
        }
        $frames[$size] = $frame
        $ordered.Add($frame)
    }
    foreach ($size in @(16, 20, 24)) {
        $audit = [IconFrames]::Audit($frames[$size])
        if ($audit -notmatch 'partial=0') { throw ($file.Name + ' ' + $audit) }
        if ($audit -notmatch 'clear=([1-9][0-9]*)') { throw ($file.Name + ' senza trasparenza ' + $audit) }
    }
    $temp = $file.FullName + '.new'
    [IconFrames]::WriteIco($temp, $ordered)
    $y = $header + $row * $rowH
    $graphics.DrawString($file.BaseName.Replace('flix-menu-','').Replace('-premium-v2',''), $font, [System.Drawing.Brushes]::Black, 6, $y + 28)
    $col = 0
    foreach ($size in @(16, 20, 24)) {
        foreach ($pair in @(
            @($previous[$size], $light),
            @($previous[$size], $dark),
            @($frames[$size], $light),
            @($frames[$size], $dark)
        )) {
            $x = $labelW + $gap + $col * ($cell + $gap)
            $brush = New-Object System.Drawing.SolidBrush $pair[1]
            $graphics.FillRectangle($brush, $x, $y, $cell, $cell)
            $brush.Dispose()
            $graphics.DrawImage($pair[0], $x, $y, $cell, $cell)
            $col++
        }
        Write-Output ($file.Name + ' ' + $size + ' ' + [IconFrames]::Audit($frames[$size]))
    }
    foreach ($bitmap in $previous.Values) { $bitmap.Dispose() }
    foreach ($frame in $frames.Values) { $frame.Dispose() }
    $cropped.Dispose()
    Move-Item -LiteralPath $temp -Destination $file.FullName -Force
    $row++
}
$graphics.Dispose()
$font.Dispose()
$smallFont.Dispose()
$board.Save($PreviewPath, [System.Drawing.Imaging.ImageFormat]::Png)
$board.Dispose()
Write-Output ("ICO premium aggiornate: " + $files.Count)
Write-Output ("Tavola=" + $PreviewPath)
