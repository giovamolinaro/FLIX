#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$FlixExe,
    [Parameter(Mandatory = $true)][string]$EvidenceDir
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
New-Item -ItemType Directory -Path $EvidenceDir -Force | Out-Null
$iss = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'FLIX-Setup-LAB.iss') -Raw
$shipReg = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Register-FlixSparsePackage.ps1') -Raw
$labReg = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Register-FlixSparsePackage.lab.ps1') -Raw
$checks = New-Object System.Collections.Generic.List[object]
function Add-Check([string]$Name, [bool]$Ok, [string]$Detail) {
    $script:checks.Add([pscustomobject]@{ name = $Name; pass = [bool]$Ok; detail = $Detail; kind = 'structural' })
}
Add-Check 'iss_no_msgbox' (-not ($iss -match '(?m)^\s*MsgBox\(')) 'nessun MsgBox diretto'
Add-Check 'iss_silent_guard' ($iss.Contains('WizardSilent') -and $iss.Contains('SuppressibleMsgBox') -and $iss.Contains('UninstallSilent')) 'dialoghi sopprimibili'
Add-Check 'iss_seal_before_configure' ($iss.IndexOf('--setup-installer-txn-seal') -lt $iss.IndexOf('--setup-configure') -and $iss.IndexOf('--setup-installer-txn-seal') -ge 0) 'sigillo prima di configure'
Add-Check 'iss_no_blind_uninstall_fallback' (($iss -split 'procedure CurUninstallStepChanged')[0] -notmatch 'defer-payload-file-removal') 'niente uninstall cieco nel rollback'
Add-Check 'iss_rollback_external_host' ($iss.Contains('Copy-FlixTxnHost.ps1') -and $iss.Contains('RollbackFromHost')) 'rollback fuori dal payload'
Add-Check 'ship_script_has_no_sparse_fault' (-not $shipReg.Contains('FLIX_BLOCK_SPARSE_REGISTER')) 'SHIP senza ramo fault'
Add-Check 'lab_script_has_sparse_fault' ($labReg.Contains('FLIX_BLOCK_SPARSE_REGISTER') -and $labReg.Contains('.flix-lab-fault-enabled')) 'LAB con blocco sparse'
Add-Check 'iss_guid_source_single' ($iss -match '#define FlixInnoAppGuid "B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C"') 'GUID sorgente senza graffe'
Add-Check 'iss_canonical_uninstall_define' ($iss -match '#define FlixCanonicalUninstallKey') 'chiave uninstall definita in preprocessore'
Add-Check 'iss_uninstall_key_no_myappid_nesting' (-not ($iss -match 'Uninstall\\\{#MyAppId\}_is1')) 'nessun nesting MyAppId nel Pascal'
Add-Check 'iss_no_myuninstallkeyid' (-not $iss.Contains('MyUninstallKeyId')) 'nessun GUID uninstall senza graffe'
$failProc = ($iss -split 'procedure FailSetup')[1] -split 'end;' | Select-Object -First 1
Add-Check 'iss_fail_setup_no_abort' ($failProc -notmatch '\bAbort\b') 'ssPostInstall: FailSetup senza Abort'
Add-Check 'iss_custom_exit_code_native' ($iss.Contains('function GetCustomSetupExitCode') -and ($iss -notmatch 'KernelExitProcess')) 'exit code via GetCustomSetupExitCode'
$postInstall = ($iss -split 'if CurStep = ssPostInstall then')[1] -split 'if CurStep = ssDone then' | Select-Object -First 1
Add-Check 'iss_post_install_exit_after_seal_fail' ($postInstall -match 'txn-seal[\s\S]*if InstallFailed then\s+Exit') 'nessuna configure dopo seal fallito'
Add-Check 'iss_post_install_exit_before_commit' ($postInstall -match 'sparse-register[\s\S]*if InstallFailed then\s+Exit[\s\S]*txn-commit') 'nessun commit dopo sparse fallito'
Add-Check 'iss_sparse_restore_not_wildcard' ((Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Unregister-FlixSparsePackage.ps1') -Raw) -notmatch 'Candidate\.06C\*') 'unregister senza wildcard'
Add-Check 'iss_appid_literal_directive' ($iss -match '(?m)^AppId=\{\{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C\}') 'AppId letterale escapato'

$work = Join-Path $env:TEMP ('flix-inst03-local-' + [guid]::NewGuid().ToString('N'))
$payload = Join-Path $work 'Programs\Flix'
$data = Join-Path $work 'Flix'
New-Item -ItemType Directory -Path $payload -Force | Out-Null
Set-Content -LiteralPath (Join-Path $payload 'foreign.bin') -Value 'keep' -Encoding ASCII
$foreignBefore = (Get-FileHash -LiteralPath (Join-Path $payload 'foreign.bin') -Algorithm SHA256).Hash
$manifestPath = Join-Path $work 'distribution-manifest.json'
$manifestJson = '{"Schema":"flix-installer-distribution/1","Files":["owned.txt","sub/new.txt"]}'
[IO.File]::WriteAllText($manifestPath, $manifestJson)
$sha = (Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash
$canonicalUninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}_is1'
& (Join-Path $PSScriptRoot 'Open-FlixInstallerTransaction.ps1') -PayloadRoot $payload -UserDataRoot $data -DistributionManifest $manifestPath -ExpectedDistributionSha $sha -UninstallRegistryKey $canonicalUninstallKey
if ($LASTEXITCODE -ne 0) { throw "Preimage script exit $LASTEXITCODE" }
New-Item -ItemType Directory -Path (Join-Path $payload 'sub') -Force | Out-Null
Set-Content -LiteralPath (Join-Path $payload 'owned.txt') -Value 'installed' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $payload 'sub\new.txt') -Value 'installed' -Encoding ASCII
function Invoke-Flix([string[]]$ArgumentList) {
    $proc = Start-Process -FilePath $FlixExe -ArgumentList $ArgumentList -Wait -PassThru -WindowStyle Hidden -RedirectStandardOutput (Join-Path $EvidenceDir 'last-stdout.txt') -RedirectStandardError (Join-Path $EvidenceDir 'last-stderr.txt')
    return $proc.ExitCode
}
$stateBeforeSeal = Get-Content -LiteralPath (Join-Path $data 'installer-transaction\active-transaction.json') -Raw
if ($stateBeforeSeal -notmatch '"PreExistingDirectories":\[') { throw 'PreExistingDirectories assente o null nello stato PS (atteso array JSON).' }
$sealCode = Invoke-Flix @('--setup-installer-txn-seal', '--payload-root', $payload, '--userdata-root', $data, '--uninstall-key', $canonicalUninstallKey)
if ($sealCode -ne 0) { throw "Seal exit $sealCode" }
& (Join-Path $PSScriptRoot 'Invoke-FlixInstallerRollback.ps1') -PayloadRoot $payload -UserDataRoot $data -UninstallRegistryKey $canonicalUninstallKey -HostExe $FlixExe -TracePath (Join-Path $EvidenceDir 'rollback-trace.txt')
$rollbackCode = $LASTEXITCODE
$ownedGone = -not (Test-Path -LiteralPath (Join-Path $payload 'owned.txt'))
$subGone = -not (Test-Path -LiteralPath (Join-Path $payload 'sub\new.txt'))
$foreignHash = (Get-FileHash -LiteralPath (Join-Path $payload 'foreign.bin') -Algorithm SHA256).Hash
$state = Get-Content -LiteralPath (Join-Path $data 'installer-transaction\active-transaction.json') -Raw
Add-Check 'preimage_script_then_core_rollback' ($rollbackCode -eq 0 -and $ownedGone -and $subGone -and $foreignHash -eq $foreignBefore -and $state.Contains('rolled-back')) "rc=$rollbackCode"
$checks | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'local-rollback-checks.json') -Encoding UTF8
$failed = @($checks | Where-Object { -not $_.pass })
if ($failed.Count -gt 0) {
    $failed | Format-Table -AutoSize | Out-String | Write-Output
    throw "Controlli locali falliti: $($failed.Count)"
}
Write-Output "LOCAL_CHECKS=$($checks.Count) PASS"
Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
