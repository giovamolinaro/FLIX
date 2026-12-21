$ErrorActionPreference = 'Stop'
$lab = Split-Path -Parent $PSScriptRoot
$tests = $PSScriptRoot
$build = Join-Path $lab 'build'
$work = Join-Path $lab 'evidence\matrix-com'
$fixtureDir = Join-Path $lab 'evidence\fixture'
$vcvars = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat'
New-Item -ItemType Directory -Force -Path $work, $fixtureDir | Out-Null

if (-not (Test-Path -LiteralPath (Join-Path $fixtureDir 'Fixture.exe'))) {
    if (-not (Test-Path -LiteralPath (Join-Path $fixtureDir 'Flix.exe'))) {
        & (Join-Path $tests 'Test-Com.ps1') | Out-Null
    }
}
if (-not (Test-Path -LiteralPath (Join-Path $fixtureDir 'Flix.exe'))) {
    Copy-Item -LiteralPath (Join-Path $fixtureDir 'Fixture.exe') -Destination (Join-Path $fixtureDir 'Flix.exe') -Force
}

$bat = Join-Path $build 'compile-matrix.bat'
@"
@echo off
set TEMP=$build
set TMP=$build
set CL=
set LINK=
cd /d "$build"
call "$vcvars" > "$build\vcvars-matrix.out.txt"
if errorlevel 1 exit /b 1
cl /nologo /utf-8 /std:c++17 /EHsc /W4 /GS /sdl /guard:cf /MT /O2 /DUNICODE /D_UNICODE /Fe"$build\Harness-Matrix.exe" /Fo"$build\Harness-Matrix.obj" /Fd"$build\Harness-Matrix.pdb" "$tests\Harness-Matrix.cpp" /link /OUT:"$build\Harness-Matrix.exe" /PDB:"$build\Harness-Matrix.pdb" /SUBSYSTEM:CONSOLE /GUARD:CF ole32.lib shell32.lib shlwapi.lib uuid.lib
if errorlevel 1 exit /b 2
exit /b 0
"@ | Set-Content -LiteralPath $bat -Encoding ascii

$log = Join-Path $lab 'evidence\harness-matrix-build.log'
cmd.exe /c "`"$bat`" > `"$log`" 2>&1"
if ($LASTEXITCODE -ne 0) {
    Get-Content -LiteralPath $log
    exit $LASTEXITCODE
}
$dll = Join-Path $build 'FlixShellModern06A.dll'
& (Join-Path $build 'Harness-Matrix.exe') $dll $work (Join-Path $fixtureDir 'Flix.exe')
$code = $LASTEXITCODE
Get-Content -LiteralPath (Join-Path $work 'matrix-results.txt')
Write-Output "MATRIX_EXIT=$code"
exit $code