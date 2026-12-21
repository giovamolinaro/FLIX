# Compila FlixShellModern06A. Tutti gli output sono assoluti e restano sotto native\build-out.
$ErrorActionPreference = 'Stop'
$native = Split-Path -Parent $PSScriptRoot
$lab = Split-Path -Parent $native
$src = Join-Path $native 'FlixShellModern06A'
$out = Join-Path $native 'build-out'
$tmp = Join-Path $lab 'tmp\cl'
New-Item -ItemType Directory -Force -Path $out, $tmp | Out-Null
$vcvars = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat'
$rc = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\rc.exe'
if (-not (Test-Path -LiteralPath $vcvars)) { throw "vcvars64.bat assente: $vcvars" }
if (-not (Test-Path -LiteralPath $rc)) { throw "rc.exe assente: $rc" }
$bat = Join-Path $out 'compile.bat'
@"
@echo off
setlocal
set TEMP=$tmp
set TMP=$tmp
set CL=
set LINK=
cd /d "$out"
call "$vcvars"
if errorlevel 1 exit /b 1
"$rc" /nologo /fo "$out\FlixShellModern06A.res" /I "$src" "$src\FlixShellModern06A.rc"
if errorlevel 1 exit /b 2
cl /nologo /utf-8 /std:c++17 /EHsc /W4 /WX /GS /sdl /guard:cf /MT /O2 /LD /DUNICODE /D_UNICODE /external:anglebrackets /external:W0 /Fo"$out\\" /Fd"$out\FlixShellModern06A.pdb" /Fe"$out\FlixShellModern06A.dll" "$src\dllmain.cpp" "$src\Module.cpp" "$src\ClassFactory.cpp" "$src\Commands.cpp" "$src\Launch.cpp" "$out\FlixShellModern06A.res" /link /DEF:"$src\FlixShellModern06A.def" /OUT:"$out\FlixShellModern06A.dll" /PDB:"$out\FlixShellModern06A.pdb" /SUBSYSTEM:WINDOWS /GUARD:CF user32.lib shell32.lib ole32.lib shlwapi.lib uuid.lib
exit /b %errorlevel%
"@ | Set-Content -LiteralPath $bat -Encoding ascii
cmd.exe /c "`"$bat`""
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Output "OK $out\FlixShellModern06A.dll"
