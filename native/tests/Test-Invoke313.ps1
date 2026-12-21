$ErrorActionPreference = 'Stop'
$lab = Split-Path -Parent $PSScriptRoot
$tests = $PSScriptRoot
$build = Join-Path $lab 'build'
$work = Join-Path $lab 'evidence\invoke313'
$vcvars = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat'
$json = Get-Content (Join-Path $lab 'catalog\shell-catalog.json') -Raw | ConvertFrom-Json
New-Item -ItemType Directory -Force -Path $work, (Join-Path $work 'layouts'), (Join-Path $work 'samples') | Out-Null

if (-not (Test-Path (Join-Path $lab 'evidence\fixture\Flix.exe'))) {
    & (Join-Path $tests 'Test-Com.ps1') | Out-Null
}
$fixture = Join-Path $lab 'evidence\fixture\Flix.exe'
$dll = Join-Path $build 'FlixShellModern06A.dll'

$bat = Join-Path $build 'compile-invokeone.bat'
@"
@echo off
call "$vcvars" > "$build\vcvars-invokeone.out.txt"
set TEMP=$build
set TMP=$build
set CL=
set LINK=
cd /d "$build"
cl /nologo /utf-8 /std:c++17 /EHsc /W3 /MT /O2 /DUNICODE /D_UNICODE /Fo"$build\InvokeOne.obj" /Fd"$build\InvokeOne.pdb" /Fe"$build\InvokeOne.exe" "$tests\InvokeOne.cpp" /link /OUT:"$build\InvokeOne.exe" /PDB:"$build\InvokeOne.pdb" ole32.lib shell32.lib shlwapi.lib uuid.lib
exit /b %errorlevel%
"@ | Set-Content $bat -Encoding ascii
cmd.exe /c "`"$bat`""
if ($LASTEXITCODE -ne 0) { throw 'compile InvokeOne' }

$out = Join-Path $work 'invoke313-results.txt'
Remove-Item $out -ErrorAction SilentlyContinue
$fail = 0; $i = 0
foreach ($cmd in $json.shellCommands) {
    $i++
    $ext = $cmd.extension
    $stem = $ext.TrimStart('.')
    $sample = Join-Path $work "samples\sample-$stem$ext"
    if (-not (Test-Path $sample)) { Set-Content -LiteralPath $sample -Value 'FLIX' -Encoding ascii }
    $layout = Join-Path $work "layouts\$i"
    New-Item -ItemType Directory -Force -Path $layout | Out-Null
    & (Join-Path $build 'InvokeOne.exe') $dll $layout $fixture $ext $cmd.targetFormat $sample
    $ok = $LASTEXITCODE -eq 0
    if (-not $ok) { $fail++ }
    "$(if ($ok) { 'PASS' } else { 'FAIL' })`tInvoke.$("{0:D3}" -f $i).$stem.$($cmd.targetFormat)" | Add-Content $out
}
"ESITO`t$(if ($fail -eq 0) { 'PASS' } else { 'FAIL' })`tfail=$fail" | Add-Content $out
Write-Output "INVOKE313 fail=$fail"
exit $(if ($fail -eq 0) { 0 } else { 1 })