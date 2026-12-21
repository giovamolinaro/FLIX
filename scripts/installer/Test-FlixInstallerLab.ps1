#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$LabRoot,
    [string]$FlixExe,
    [switch]$AllowPublish
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (-not $FlixExe) { $FlixExe = Join-Path $repo 'src\Flix\bin-lab\Release\win-x64\Flix.exe' }
if (-not (Test-Path -LiteralPath $FlixExe)) {
    if (-not $AllowPublish) { throw "Flix.exe LAB assente: $FlixExe (nessuna compilazione automatica)." }
    & dotnet publish (Join-Path $repo 'src\Flix\Flix.csproj') -c Release -r win-x64 -p:FlixLabBuild=true -o (Split-Path $FlixExe) 2>&1 | Out-Null
}
$evidence = Join-Path $LabRoot 'evidence'
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
$results = New-Object System.Collections.Generic.List[object]
function Add-Test($name, $ok, $detail) {
    $results.Add([pscustomobject]@{ test = $name; pass = [bool]$ok; detail = $detail }) | Out-Null
}
function Test-RobocopyOk {
    param([int]$ExitCode)
    return ($ExitCode -ge 0 -and $ExitCode -le 7)
}
$work = Join-Path $env:TEMP ('flix-inst-test-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path (Join-Path $work 'Programs\Flix'),(Join-Path $work 'Flix') -Force | Out-Null
$payload = Join-Path $work 'Programs\Flix'
$ship = Join-Path $LabRoot 'build-ship-installer'
if (-not (Test-Path -LiteralPath $ship)) { $ship = Join-Path $LabRoot '..\..\FLIX-MF03-INSTALLER-20261202123257\build-ship-installer' }
if (-not (Test-Path -LiteralPath $ship)) { throw 'Payload installer assente nel laboratorio.' }
& robocopy $ship $payload /E /NFL /NDL /NJH /NJS /nc /ns /np | Out-Null
Add-Test 'robocopy_payload' (Test-RobocopyOk $LASTEXITCODE) "rc=$LASTEXITCODE"
if (-not (Test-Path -LiteralPath (Join-Path $payload 'Flix.dll'))) { throw 'Copia payload incompleta: Flix.dll assente.' }
$env:FLIX_LAB_ROOT = $work
$env:FLIX_TEST_EVIDENCE_ROOT = $evidence
& $FlixExe --test-input 2>&1 | Out-Null
$inputJson = Join-Path $evidence 'logs\input-tests.json'
if (-not (Test-Path -LiteralPath $inputJson)) {
    Add-Test 'input_tests_report' $false 'installer-lab: input-tests.json assente'
}
else {
    Add-Test 'input_tests_report' $true 'installer-lab'
    $j = Get-Content -LiteralPath $inputJson -Raw | ConvertFrom-Json
    foreach ($n in @('setup_configure_in_place','setup_configure_idempotent','setup_install_same_payload_routes_configure','setup_prepare_uninstall_in_place','setup_configure_menu_failure_no_marker','setup_installer_transaction_begin_commit','setup_installer_transaction_rollback','setup_uninstall_installer_residuals','engine_concurrent_gate')) {
        Add-Test $n $j.checks.$n "input-tests"
    }
}
$runner = $FlixExe
Push-Location $payload
try {
    & $runner --setup-configure --lab-root $work --skip-registry 2>&1 | Out-Null
    Add-Test 'configure_real_cmd_exit' ($LASTEXITCODE -eq 0) "exit=$LASTEXITCODE runner=lab"
    Add-Test 'configure_marker' (Test-Path -LiteralPath (Join-Path $payload '.flix-install.json')) 'marker'
    Add-Test 'configure_manifest' (Test-Path -LiteralPath (Join-Path $payload 'flix-payload-manifest.json')) 'manifest'
    $prev = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $runner --setup-configure --lab-root $work --simulate-menu-registration-failure --skip-registry 2>&1 | Out-Null
    $simExit = $LASTEXITCODE
    $ErrorActionPreference = $prev
    Add-Test 'configure_simulated_fail_exit' ($simExit -ne 0) "exit=$simExit"
    & $runner --setup-configure --lab-root $work --skip-registry 2>&1 | Out-Null
    Add-Test 'configure_after_sim_exit' ($LASTEXITCODE -eq 0) "exit=$LASTEXITCODE"
    & $runner --setup-installer-txn-begin --lab-root $work --skip-registry 2>&1 | Out-Null
    Add-Test 'txn_begin_exit' ($LASTEXITCODE -eq 0) "exit=$LASTEXITCODE"
    $dll = Join-Path $payload 'Flix.dll'
    if (Test-Path -LiteralPath $dll) {
        $before = [IO.File]::ReadAllBytes($dll)
        $stream = [IO.File]::Open($dll, [IO.FileMode]::Open, [IO.FileAccess]::Write, [IO.FileShare]::Read)
        try { $stream.WriteByte(0) } finally { $stream.Dispose() }
        & $runner --setup-installer-txn-rollback --lab-root $work --skip-registry 2>&1 | Out-Null
        $rbOk = $LASTEXITCODE -eq 0
        $after = [IO.File]::ReadAllBytes($dll)
        $same = $rbOk -and ($before.Length -eq $after.Length)
        if ($same) { for ($i = 0; $i -lt $before.Length; $i++) { if ($before[$i] -ne $after[$i]) { $same = $false; break } } }
        Add-Test 'txn_rollback_restores_dll' $same "dll-bytes rollback_exit=$LASTEXITCODE"
        if (-not $same) {
            $backupRoot = Join-Path $work 'Flix\backup'
            Add-Test 'txn_rollback_keeps_backup_if_incomplete' ((Test-Path -LiteralPath $backupRoot) -and (@(Get-ChildItem -LiteralPath $backupRoot -Recurse -File -ErrorAction SilentlyContinue).Count -gt 0)) 'backup-preserved'
        }
    }
    & $runner --setup-installer-txn-commit --lab-root $work --skip-registry 2>&1 | Out-Null
    $commitOk = $LASTEXITCODE -eq 0
    Add-Test 'txn_commit_exit' $commitOk "exit=$LASTEXITCODE"
    $backupAfter = Join-Path $work 'Flix\backup'
    $backupLeft = Test-Path -LiteralPath $backupAfter
    if ($backupLeft) {
        $leftCount = @(Get-ChildItem -LiteralPath $backupAfter -Recurse -File -ErrorAction SilentlyContinue).Count
        Add-Test 'txn_commit_backup_pruned' ($commitOk -and $leftCount -eq 0) "files_left=$leftCount"
    }
    else {
        Add-Test 'txn_commit_backup_pruned' $commitOk 'no-backup-dir'
    }
}
finally { Pop-Location }
$reportPath = Join-Path $evidence 'installer-lab-tests.json'
if (-not $results.Count) { Add-Test 'harness_empty' $false 'nessun test registrato' }
$pass = @($results | Where-Object { $_.pass }).Count
$fail = @($results | Where-Object { -not $_.pass }).Count
$summary = [pscustomobject]@{ pass = $pass; fail = $fail; tests = $results }
$summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $reportPath -Encoding UTF8
Write-Output "INST_TESTS pass=$pass fail=$fail report=$reportPath"
if ($fail -gt 0) { exit 1 }