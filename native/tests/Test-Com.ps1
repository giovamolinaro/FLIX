$ErrorActionPreference = 'Stop'
$lab = Split-Path -Parent $PSScriptRoot
$tests = $PSScriptRoot
$build = Join-Path $lab 'build'
$work = Join-Path $lab 'evidence\com-work'
$fixtureDir = Join-Path $lab 'evidence\fixture'
$vcvars = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat'
New-Item -ItemType Directory -Force -Path $work, $fixtureDir | Out-Null

$bat = Join-Path $build 'compile-tests.bat'
@"
@echo off
set TEMP=$build
set TMP=$build
set CL=
set LINK=
cd /d "$build"
call "$vcvars" > "$build\vcvars-tests.out.txt"
if errorlevel 1 exit /b 1
cl /nologo /utf-8 /std:c++17 /EHsc /W4 /WX /GS /sdl /guard:cf /MT /O2 /DUNICODE /D_UNICODE /Fe"$fixtureDir\Fixture.exe" /Fo"$build\Fixture.obj" /Fd"$build\Fixture.pdb" "$tests\Fixture.cpp" /link /OUT:"$fixtureDir\Fixture.exe" /PDB:"$build\Fixture.pdb" /SUBSYSTEM:CONSOLE /GUARD:CF shell32.lib shlwapi.lib
if errorlevel 1 exit /b 2
cl /nologo /utf-8 /std:c++17 /EHsc /W4 /WX /GS /sdl /guard:cf /MT /O2 /DUNICODE /D_UNICODE /Fe"$build\Harness.exe" /Fo"$build\Harness.obj" /Fd"$build\Harness.pdb" "$tests\Harness.cpp" /link /OUT:"$build\Harness.exe" /PDB:"$build\Harness.pdb" /SUBSYSTEM:CONSOLE /GUARD:CF ole32.lib shell32.lib shlwapi.lib uuid.lib
if errorlevel 1 exit /b 3
exit /b 0
"@ | Set-Content -LiteralPath $bat -Encoding ascii

$log = Join-Path $lab 'evidence\harness-build.log'
cmd.exe /c "`"$bat`" > `"$log`" 2>&1"
if ($LASTEXITCODE -ne 0) {
    Get-Content -LiteralPath $log
    exit $LASTEXITCODE
}
Copy-Item -LiteralPath (Join-Path $fixtureDir 'Fixture.exe') -Destination (Join-Path $fixtureDir 'Flix.exe') -Force
Set-Content -LiteralPath (Join-Path $fixtureDir 'Flix.dll') -Value 'fixture' -Encoding ascii
$dll = Join-Path $build 'FlixShellModern06A.dll'
$core = if ($env:FLIX_CONS_CORE_EXE) { $env:FLIX_CONS_CORE_EXE } else { Join-Path $lab 'payload-copy\Flix.exe' }
$coreArg = 'NONE'
$labArg = 'NONE'
$pngArg = 'NONE'
if (Test-Path -LiteralPath $core) {
    $coreArg = $core
    $labArg = Join-Path $lab 'evidence\core-user'
    New-Item -ItemType Directory -Force -Path $labArg | Out-Null
    $pngDir = Join-Path $lab 'evidence\conversion'
    New-Item -ItemType Directory -Force -Path $pngDir | Out-Null
    $pngArg = Join-Path $pngDir 'sorgente.png'
    Add-Type -AssemblyName System.Drawing
    $bitmap = New-Object System.Drawing.Bitmap 32, 24
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.Clear([System.Drawing.Color]::FromArgb(255, 20, 80, 160))
    $bitmap.Save($pngArg, [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose()
    $bitmap.Dispose()
}
$pngHash = if ($pngArg -ne 'NONE') { (Get-FileHash -LiteralPath $pngArg -Algorithm SHA256).Hash } else { '' }
& (Join-Path $build 'Harness.exe') $dll $work (Join-Path $fixtureDir 'Flix.exe') $coreArg $labArg $pngArg
$code = $LASTEXITCODE
Write-Output "HARNESS_EXIT=$code"
Get-Content -LiteralPath (Join-Path $work 'com-results.txt')
if ($pngArg -ne 'NONE') {
    $pngAfter = (Get-FileHash -LiteralPath $pngArg -Algorithm SHA256).Hash
    $jpg = Join-Path (Split-Path -Parent $pngArg) 'sorgente.converted.jpg'
    $jpgOk = $false
    $jpgDetail = 'output assente'
    if (Test-Path -LiteralPath $jpg) {
        $image = [System.Drawing.Image]::FromFile($jpg)
        $format = $image.RawFormat.Guid
        $jpegGuid = [System.Drawing.Imaging.ImageFormat]::Jpeg.Guid
        $jpgOk = $image.Width -eq 32 -and $image.Height -eq 24 -and $format -eq $jpegGuid
        $jpgDetail = "dim=$($image.Width)x$($image.Height) jpeg=$($format -eq $jpegGuid) bytes=$((Get-Item -LiteralPath $jpg).Length)"
        $image.Dispose()
    }
    $same = $pngHash -eq $pngAfter
    Write-Output ("JPEG_VALID=$jpgOk $jpgDetail originale-invariato=$same")
    if (-not $jpgOk -or -not $same) { exit 4 }
}
exit $code
