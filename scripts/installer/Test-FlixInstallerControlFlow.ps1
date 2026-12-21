#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$EvidenceDir
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Path $EvidenceDir -Force | Out-Null
$issPath = Join-Path $PSScriptRoot 'FLIX-Setup-LAB.iss'
$iss = Get-Content -LiteralPath $issPath -Raw
$checks = New-Object System.Collections.Generic.List[object]
function Add-Check([string]$Name, [bool]$Ok, [string]$Detail) {
    [void]$checks.Add([pscustomobject]@{ name = $Name; pass = [bool]$Ok; detail = $Detail; kind = 'structural' })
}

$postInstall = ($iss -split 'if CurStep = ssPostInstall then')[1] -split 'if CurStep = ssDone then' | Select-Object -First 1
$failProc = ($iss -split 'procedure FailSetup')[1] -split 'end;' | Select-Object -First 1

Add-Check 'fail_setup_preserves_first_exit' ($failProc -match 'if InstallFailed then') 'FailSetup non sovrascrive il primo exit'
Add-Check 'post_install_guard_after_seal' ($postInstall -match 'txn-seal[\s\S]*if InstallFailed then\s+Exit') 'stop dopo seal fallito'
Add-Check 'post_install_guard_after_configure' ($postInstall -match 'configure[\s\S]*if InstallFailed then\s+Exit[\s\S]*sparse-register') 'stop prima di sparse dopo configure'
Add-Check 'post_install_guard_before_commit' ($postInstall -match 'sparse-register[\s\S]*if InstallFailed then\s+Exit[\s\S]*txn-commit') 'stop prima di commit dopo sparse'
Add-Check 'uninstall_key_assert_rollback' ($postInstall -match 'uninstall-key-assert[\s\S]*RollbackFromHost') 'assert post-copia con rollback'
Add-Check 'no_configure_after_install_failed_entry' (
    $postInstall -match 'if InstallFailed then\s+Exit;\s+KeyErr := VerifyUninstallKeyOrError'
) 'ingresso ssPostInstall interrotto se già fallita'
Add-Check 'independent_assert_include' ($iss -match 'FlixInstallerUninstallKeyAssert\.inc') 'asserzione condivisa non circolare'
Add-Check 'sparse_rollback_result_checked' ($postInstall -match 'sparse-register[\s\S]*if not RollbackFromHost\(''sparse-register''\)' -and $postInstall -notmatch 'RunChild\(''sparse-rollback''') 'sparse register usa il solo orchestratore'
Add-Check 'uninstall_prepare_before_sparse' (
    $iss.IndexOf('--setup-uninstall --defer-payload-file-removal') -lt $iss.IndexOf('sparse-unregister') -and $iss.IndexOf('uninstall-prepare') -ge 0
) 'sparse dopo uninstall-prepare'
Add-Check 'uninstall_silent_remove_userdata' ($iss -match 'UninstallSilent and \(CompareText\(ParamVal') 'FLIXREMOVEUSERDATA con UninstallSilent'
Add-Check 'sparse_restore_from_transaction' ($iss -match 'function RollbackFromHost[\s\S]*Invoke-FlixInstallerRollback\.ps1') 'restore nel percorso unico di rollback'
$code4 = [regex]::Match($postInstall, 'if Code = 4 then\s+begin\s+([\s\S]*?)\r?\n\s*end\b').Groups[1].Value
Add-Check 'commit_restores_sparse_on_fail' ($postInstall -match 'else[\s\S]*RollbackFromHost\(''txn-commit''\)' -and $code4 -notmatch 'RollbackFromHost') 'commit non persistito usa l''orchestratore; il codice 4 no'
Add-Check 'commit_cleanup_incomplete_no_rollback' ($postInstall -match 'Code = 4[\s\S]*txn-commit-cleanup') 'commit persistito senza rollback'
Add-Check 'uninstall_prepare_restore_on_sparse_fail' ($iss -match 'uninstall-prepare-restore') 'restore preparazione se sparse-unregister fallisce'
Add-Check 'uninstall_commit_before_native_delete' ($iss -match 'uninstall-commit' -and $iss.IndexOf('uninstall-commit') -lt $iss.IndexOf('usPostUninstall')) 'punto di non ritorno prima della pulizia nativa'
Add-Check 'uninstall_prune_after_native' ($iss -match "CurUninstallStep = usPostUninstall[\s\S]*uninstall-prune") 'prune dopo usPostUninstall'

$checks | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'controlflow-checks.json') -Encoding UTF8
$failed = @($checks | Where-Object { -not $_.pass })
if ($failed.Count -gt 0) {
    $failed | Format-Table -AutoSize | Out-String | Write-Output
    throw "Controlli control-flow falliti: $($failed.Count)"
}
Write-Output "CONTROLFLOW_CHECKS=$($checks.Count) PASS"